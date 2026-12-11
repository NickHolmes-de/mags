using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Mags.Store.Queries;
using Mags.Text;
using Mags.Voice.Speaking;

namespace Mags.Voice.Llm;

/// <summary>
/// The <c>query</c> tool's runner (docs/crew-member-query.md): runs the LLM's SQL on the guarded connection, and gives its result as a
/// tool's result, at most <see cref="MostRows"/> rows and <see cref="MostBytes"/>, with the count of all its rows. Each
/// value is cleaned or rounded by its column's kind: a plain column by the kind of the table's column it is read from
/// (<see cref="StoreTables.Kinds"/>), and a computed one as a figure whose unit its name's ending gives
/// (<see cref="QueryViews.UnitOf"/>), but for one that is one call of a function giving a store's name, such as
/// <c>place_named</c>, which leaves as a name (docs/crew-member-query.md "The Query", <see cref="QueryColumns"/>). Any other computed column that
/// holds text, or whose name has no unit, or a plain column of no kind, gives an error instead, so that every value
/// leaves with its kind; so does a view's column beside an aggregate with no <c>GROUP BY</c>, which would be any one
/// row's of those folded (<see cref="QueryColumns.BareColumnBesideFold"/>, #663). A computed value equal to a number the
/// query wrote (<see cref="QueryNumbers"/>) is sent, but not allowed by the result, so that the model can't pass off a
/// figure of its own as the store's, a number of the outer <c>ORDER BY</c> among them unless every row is sent and the
/// outer select has no <c>LIMIT</c> (#552); a plain column's values come from the store, and are allowed whatever the query
/// filtered on. So is the result's row count, and the count of the rows not sent, when the query may have chosen it
/// (<see cref="QueryNumbers.WrittenNumbers.HoldsCount"/>).
/// </summary>
/// <param name="ran">Given each run, for <c>measure-llm</c>, whose store is made up; the app passes none (DATA-19).</param>
public sealed partial class StoreQueryTool(QueryConnection connection, Action<StoreQueryRun>? ran = null) : IStoreQueries
{
    public const int MostRows = 20;
    public const int MostBytes = 8 * 1024;

    /// <summary>The most characters of SQL a query may hold, as the tool's schema's <c>maxLength</c> counts them.</summary>
    public const int MostSqlCharacters = 2 * 1024;

    /// <summary>The note of a query with no store to read: SQLite failed to open it, or it could not be made fresh.</summary>
    public const string NoStoreNote = "the books cannot be read now";

    /// <summary>
    /// The spread in words, sent as <c>middle_half</c> with a result that holds quartiles, so that the model, which calls
    /// the quartiles the middle half of its own accord, says a "half" the result holds and the number check passes (#432).
    /// </summary>
    public const string MiddleHalf = "half of the rows lie between the quartiles";

    /// <summary>
    /// The note of a result where <c>percentile_cont</c> gave null over too few rows, so that the model reads and says
    /// each row instead of the median alone, and names no least count, which no result holds (#432).
    /// </summary>
    public const string TooFewNote = "too few rows for a spread: query each row and say each one";

    /// <summary>
    /// The views a name the player says may be held in, each with its name's column: a ship, a component or an item.
    /// A name said without its kind ("the Tempest") is looked for in whichever the model guesses (#493).
    /// </summary>
    private static readonly (string View, string Column)[] NameViews = [("ships", "name"), ("components", "component"), ("items", "item")];

    /// <summary>The most names of one query looked for in the other views, so that a query can't make many lookups.</summary>
    private const int MostNamesLookedFor = 4;

    /// <summary>The kind of a computed column that is one call of a function giving a store's name (docs/crew-member-query.md "The Query").</summary>
    private static readonly StoreColumn NameKind = new(StoreKind.Name);

    /// <summary>The kind of a computed column that is one call of a function giving a fixed word (docs/crew-member-query.md "The Views").</summary>
    private static readonly StoreColumn WordKind = new(StoreKind.Word);

    /// <summary>What follows <c>net_outcome</c>'s word in a result, as in "profit overall" (#551).</summary>
    internal const string NetWordEnding = "overall";

    /// <summary>The endings a computed column's name may take, as the error that asks for one lists them.</summary>
    private static readonly string UnitEndings = string.Join(", ", QueryViews.Endings.Select(e => "_" + e.Ending));

    /// <summary>A query's answer when there is no store to read.</summary>
    public static StoreQueryRun NoStore(string sql) => Error(sql, NoStoreNote, TimeSpan.Zero);

    public Task<StoreQueryRun> RunAsync(string sql, CancellationToken cancellation) => Task.FromResult(Run(sql));

    // Read at the first call and kept, for measure-llm's made-up store, which is never written again; the app's
    // StoreQueries keeps them itself, by the store of places, and calls ReadNames.
    private UniverseNames? _names;

    /// <summary>The universe's names, read on the first call and kept, whatever the read gave.</summary>
    public Task<UniverseNames> NamesAsync(CancellationToken cancellation) => Task.FromResult(_names ??= ReadNames());

    /// <summary>The universe's names, read now on the guarded connection; <see cref="UniverseNames.None"/> when a read is refused.</summary>
    public UniverseNames ReadNames()
    {
        try
        {
            return UniverseNames.Read(connection);
        }
        catch (QueryRefusedException)
        {
            return UniverseNames.None;
        }
    }

    public Task<BriefingFacts> BriefingAsync(CancellationToken cancellation) => Task.FromResult(ReadBriefing());

    /// <summary>
    /// Where the player is, the place's description, the ship, its maker's entry and whether the charts are dated, from
    /// <c>now</c> joined to <c>places</c>, so that a place is named only where the store of places holds it, never by a
    /// name the log gave with no store to map it. A place has a row for each service, so the first is taken. The ship's
    /// entry is that of a record <c>ships</c>' <c>ship</c> names as <c>now</c> does: one with an entry first, then the
    /// stock record, so that two records of one spoken name give the same entry each time.
    /// </summary>
    internal const string BriefingWhereSql =
        "SELECT p.place, p.body, p.system, p.description, n.ship, n.charts_dated, s.description FROM now n " +
        "LEFT JOIN places p ON p.place = n.place AND p.body IS n.body AND p.system IS n.system " +
        "LEFT JOIN ships s ON s.ship = n.ship ORDER BY s.description IS NULL, s.stock = 'yes' DESC LIMIT 1";

    /// <summary>
    /// What the briefing takes from the store, read now on the guarded connection (docs/voice-llm-briefing.md "Where
    /// and the Ship"): each name made a <see cref="GameName"/>, and the description as the view gives it, which
    /// <see cref="BriefingFacts"/> cleans and cuts as a result's is;
    /// <see cref="BriefingFacts.None"/> when the read is refused.
    /// </summary>
    public BriefingFacts ReadBriefing()
    {
        try
        {
            var where = connection.Run(BriefingWhereSql, 1).Rows is [var row, ..] ? row : null;
            return new BriefingFacts(
                GameName.Of(where?[0] as string),
                GameName.Of(where?[1] as string),
                GameName.Of(where?[2] as string),
                where?[3] as string,
                GameName.Of(where?[4] as string),
                where?[5] as string == StoreTables.Yes,
                where?[6] as string);
        }
        catch (QueryRefusedException)
        {
            return BriefingFacts.None;
        }
    }

    /// <summary>The words <see cref="Unguarded"/> names arithmetic beside a number the query wrote with.</summary>
    public const string ArithmeticOnItsNumbers = "arithmetic on a number it wrote";

    /// <summary>The words <see cref="Unguarded"/> names an average of rates with.</summary>
    public const string AverageOfRates = "an average of rates";

    /// <summary>
    /// What a query does that the guards can't see (docs/crew-member-query.md, "What the guards can't rule out"), for
    /// <c>measure-llm</c> to name and nothing to refuse: an arithmetic operator beside a number it wrote
    /// (<c>SELECT 49999 + 1 AS profit_auec</c>, or <c>hydrogen_share * 100</c>), or <c>avg()</c> over a rate, where a
    /// group's rate is pooled. Null for neither, and the first when both. It reads the text, not the query's meaning,
    /// so it errs towards naming.
    /// </summary>
    public static string? Unguarded(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        return QueryNumbers.Of(sql).Arithmetic ? ArithmeticOnItsNumbers
            : AverageOfRate().IsMatch(sql) ? AverageOfRates
            : null;
    }

    // A rate's column, or a division inside avg(), as avg(profit_auec / hours) is.
    [GeneratedRegex(@"\bavg\s*\([^)]*(rate|per_hour|/)",RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AverageOfRate();

    // A string literal that is net_outcome's word as a result gives it, as 'loss overall'.
    [GeneratedRegex(@"'(?<word>profit|loss|even)\s+overall'", RegexOptions.CultureInvariant)]
    private static partial Regex ResultWord();

    /// <summary>Runs the SQL, and gives the result or the error the LLM is answered with.</summary>
    public StoreQueryRun Run(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var started = Stopwatch.GetTimestamp();
        StoreQueryRun result;
        // A word copied from a result as it reads there would match nothing in the SQL, and a rank's CASE would then
        // take a loss as a profit with no error, so it is refused (#551).
        if (ResultWord().Match(sql) is { Success: true } copied)
        {
            result = Error(sql, $"'{copied.Groups["word"].Value} {NetWordEnding}' is how a result reads net_outcome's word: in a query write '{copied.Groups["word"].Value}'", TimeSpan.Zero);
            ran?.Invoke(result);
            return result;
        }

        try
        {
            var rows = connection.Run(sql, MostRows);
            result = Written(sql, rows, connection.NameFunctions, rows.Count == 0 ? () => Elsewhere(sql) : null, started);
        }
        catch (QueryRefusedException e)
        {
            result = Error(sql, WithViewsColumns(sql, e.Message), Stopwatch.GetElapsedTime(started));
        }

        ran?.Invoke(result);
        return result;
    }

    /// <summary>
    /// SQLite's error for a missing column with the columns of the one view the query reads, in the view's order, so
    /// that the model writes the query again rather than give up on the question (#656). Any other error is as it is,
    /// and so is one of a query that reads several views, or has a common table expression or a subquery, since the
    /// column can't then be put down to one view. The tables are read from the <c>FROM</c>s and <c>JOIN</c>s, outside
    /// strings and comments. The columns are the code's own (<see cref="QueryViews.ViewColumns"/>), never text from the game.
    /// </summary>
    internal static string WithViewsColumns(string sql, string error)
    {
        if (!error.StartsWith("no such column:", StringComparison.Ordinal))
        {
            return error;
        }

        var code = StringOrComment().Replace(sql, " ");
        if (WithOrSubquery().IsMatch(code))
        {
            return error;
        }

        var read = Sources().Matches(code)
            .SelectMany(m => m.Groups["view"].Captures)
            .Select(c => c.Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return read is [var view] && QueryViews.ViewColumns.TryGetValue(view, out var columns)
            ? $"{error}; {view.ToLowerInvariant()} has {string.Join(", ", columns)}"
            : error;
    }

    // A string literal or a comment, a block comment left open to the end included.
    [GeneratedRegex(@"'(?:[^']|'')*'|--[^\n]*|/\*.*?(?:\*/|$)", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex StringOrComment();

    // A WITH at the start, or a bracket that opens a SELECT.
    [GeneratedRegex(@"^\s*WITH\b|\(\s*SELECT\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WithOrSubquery();

    // The tables of a FROM or a JOIN, each with its schema, its quotes and its alias, those after commas among them.
    [GeneratedRegex(
        """
        \b(?:FROM|JOIN)\s+(?:\w+\.)?["\[`]?(?<view>\w+)["\]`]?(?:\s+(?:AS\s+)?(?!(?:WHERE|GROUP|ORDER|LIMIT|HAVING|WINDOW|ON|USING|JOIN|LEFT|INNER|CROSS|NATURAL|FULL|RIGHT|OUTER)\b)\w+)?(?:\s*,\s*(?:\w+\.)?["\[`]?(?<view>\w+)["\]`]?(?:\s+(?:AS\s+)?(?!(?:WHERE|GROUP|ORDER|LIMIT|HAVING|WINDOW|ON|USING|JOIN|LEFT|INNER|CROSS|NATURAL|FULL|RIGHT|OUTER)\b)\w+)?)*
        """,
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Sources();

    private static StoreQueryRun Error(string sql, string note, TimeSpan took) =>
        new(sql, JsonSerializer.SerializeToUtf8Bytes(new ToolError(note), LlmJson.Default.ToolError), [], [], note, took);

    /// <summary>
    /// The note of a query with no row that matched a name with <c>LIKE</c> on the name's column of one of
    /// <see cref="NameViews"/> it reads, when that view holds no such name and another of them does; null otherwise.
    /// Each name is looked for as the query wrote its pattern, on the same guarded connection, so that the lookup reads
    /// only what a query may, and all the lookups share one query's time, so that they add at most that to the call.
    /// </summary>
    private string? Elsewhere(string sql)
    {
        var read = ReadView().Matches(sql).Select(m => m.Groups["view"].Value).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var named = NameLike().Matches(sql)
            .Select(m => (View: NameViews.First(v => v.Column.Equals(m.Groups["column"].Value, StringComparison.OrdinalIgnoreCase)), Pattern: m.Groups["pattern"].Value))
            .Where(n => read.Contains(n.View.View))
            .Distinct()
            .Take(MostNamesLookedFor);
        var lookups = Stopwatch.StartNew();
        foreach (var (view, pattern) in named)
        {
            // A view that holds the name gave no row for another reason, such as another filter.
            if (Holds(view, pattern, lookups) is not false)
            {
                continue;
            }

            var holding = new List<string>();
            foreach (var other in NameViews.Where(v => v != view))
            {
                switch (Holds(other, pattern, lookups))
                {
                    case true:
                        holding.Add(other.View);
                        break;
                    case null:
                        return null;
                }
            }

            if (holding.Count > 0)
            {
                return ElsewhereNote(view.View, holding);
            }
        }

        return null;
    }

    /// <summary>
    /// The note of a result with no row from one of <see cref="NameViews"/>, where a name the query matched with
    /// <c>LIKE</c> is held in another of them, so that the model reads the view that holds it rather than say the books
    /// hold no such thing (#493). It names only views, and holds no number.
    /// </summary>
    internal static string ElsewhereNote(string read, IReadOnlyList<string> holding) =>
        $"no row: no {read.TrimEnd('s')} has that name, but {string.Join(" and ", holding)} {(holding.Count == 1 ? "holds" : "hold")} it: query {(holding.Count == 1 ? "it" : "them")} before answering";

    /// <summary>
    /// Whether the view holds a row whose name matches the pattern, as SQL's <c>LIKE</c> matches it; null once the
    /// lookups have taken a query's time, or when the lookup fails, so that no note is given on a guess.
    /// </summary>
    private bool? Holds((string View, string Column) view, string pattern, Stopwatch lookups)
    {
        if (lookups.Elapsed >= QueryConnection.MostTime)
        {
            return null;
        }

        try
        {
            // The pattern is the query's own string literal, its quotes doubled as it wrote them.
            var rows = connection.Run($"SELECT count(*) AS name_count FROM {view.View} WHERE {view.Column} LIKE '{pattern}'", 1);
            return rows.Rows is [[long count, ..], ..] && count > 0;
        }
        catch (QueryRefusedException)
        {
            return null;
        }
    }

    // A view of NameViews in a FROM, a JOIN or after a comma among the tables.
    [GeneratedRegex(@"(?:\b(?:FROM|JOIN)\s+|,\s*)(?<view>ships|components|items)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ReadView();

    // A name's column of NameViews, with or without its table's alias, then LIKE (never NOT LIKE) and a string literal,
    // its doubled quotes kept as written, with no ESCAPE after it, since the lookup matches the pattern without one.
    [GeneratedRegex(@"(?<![\w.])(?:\w+\.)?(?<column>name|component|item)\s+LIKE\s+'(?<pattern>(?:[^']|'')*)'(?!\s*ESCAPE\b)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NameLike();

    /// <summary>
    /// The note of a query that selects a view's column beside an aggregate with no <c>GROUP BY</c>, which folds every
    /// row into one, the column's value from any one of them (#663). It names the column as the query wrote it.
    /// </summary>
    internal static string BareColumnNote(string column) =>
        $"not allowed: an aggregate with no GROUP BY folds every row into one, and {column} beside it would be any one row's: GROUP BY {column}, or select each row's own columns with no aggregate";

    /// <param name="elsewhere">The note of a result with no row, worked out only once its columns have passed.</param>
    private static StoreQueryRun Written(string sql, QueryRows rows, IReadOnlySet<string> nameFunctions, Func<string?>? elsewhere, long started)
    {
        var took = Stopwatch.GetElapsedTime(started);

        // A view's column beside an aggregate with no GROUP BY comes from any one row of those folded, and reads as one
        // run's beside the figure of them all, so it is refused (#663).
        if (QueryColumns.BareColumnBesideFold(sql, QueryViews.Aggregates) is { } bare)
        {
            return Error(sql, BareColumnNote(bare), took);
        }

        // A computed column that is one call of a function giving a store's name leaves as a name (docs/crew-member-query.md "The Query"). The
        // calls are read from the SQL, and count only where its columns are the result's, one for one.
        var calls = QueryColumns.NameCalls(sql, nameFunctions);
        if (calls.Count != rows.Columns.Count)
        {
            calls = [];
        }

        // So does one call of a function that gives a fixed word, as net_outcome's word for a net profit, as a word (docs/crew-member-query.md "The Views").
        var wordCalls = QueryColumns.NameCalls(sql, QueryViews.WordFunctions);
        if (wordCalls.Count != rows.Columns.Count)
        {
            wordCalls = [];
        }

        var kinds = new StoreColumn[rows.Columns.Count];
        for (var i = 0; i < kinds.Length; i++)
        {
            var column = rows.Columns[i];
            if (column.Origin is { } origin)
            {
                if (!StoreTables.Kinds.TryGetValue($"{origin.Database}.{origin.Table}.{origin.Column}", out var kind))
                {
                    return Error(sql, $"the column {column.Name} has no kind: select it as the view gives it", took);
                }

                kinds[i] = kind;
            }
            else if (calls.Count > 0 && calls[i])
            {
                kinds[i] = NameKind;
            }
            else if (wordCalls.Count > 0 && wordCalls[i])
            {
                kinds[i] = WordKind;
            }
            else if (QueryViews.UnitOf(column.Name) is { } unit)
            {
                kinds[i] = new StoreColumn(StoreKind.Figure, unit);
            }
            else
            {
                return Error(sql, $"the computed column {column.Name} has no unit: name it with an ending such as {UnitEndings}", took);
            }
        }

        var written = QueryNumbers.Of(sql);
        var cleaned = new List<string?[]>();
        var withheld = new List<bool[]>();
        var withheldWhole = new List<bool[]>();
        foreach (var row in rows.Rows)
        {
            var values = new string?[row.Length];
            var ownNumbers = new bool[row.Length];
            var ownNumbersWhole = new bool[row.Length];
            for (var i = 0; i < row.Length; i++)
            {
                var computed = rows.Columns[i].Origin is null;
                if (Clean(row[i], kinds[i], computed) is not { } value)
                {
                    if (row[i] is not null)
                    {
                        return Error(sql, $"the computed column {rows.Columns[i].Name} gave text: a computed column may hold only a figure", took);
                    }

                    continue;
                }

                // A word function's word, net_outcome's the only one (QueryViews.WordFunctions), is the group's net,
                // never each row's, and leaves saying so, so that a group with a run that lost money is never spoken
                // as all profit (#551). Its SQL value stays the bare word for a CASE.
                values[i] = computed && kinds[i].Kind == StoreKind.Word ? $"{value} {NetWordEnding}" : value;

                // A name a function gave is the store's, never a number of the query's, and the number check reads it as a name.
                // The outer ORDER BY's numbers withhold it too, unless every row is sent, which is known only once the
                // result fits (#552).
                ownNumbers[i] = computed && kinds[i].Kind == StoreKind.Figure && IsWritten(row[i], value, written, sentWhole: false);
                ownNumbersWhole[i] = computed && kinds[i].Kind == StoreKind.Figure && IsWritten(row[i], value, written, sentWhole: true);
            }

            cleaned.Add(values);
            withheld.Add(ownNumbers);
            withheldWhole.Add(ownNumbersWhole);
        }

        var nameNote = elsewhere?.Invoke();
        took = Stopwatch.GetElapsedTime(started);

        // Rows are left out from the end until the result fits its bound.
        for (var kept = cleaned.Count; kept >= 0; kept--)
        {
            var middleHalf = HoldsQuartiles(rows, cleaned, kept) ? MiddleHalf : null;
            var json = Json(rows.Columns, cleaned, kept, rows.Count, middleHalf, ShowsTooFew(rows, kept) ? TooFewNote : nameNote);
            if (json.Length <= MostBytes)
            {
                // The names and values of the rows sent, and only those, are kept for the number check.
                var names = new List<string>();
                // A row count the query may have chosen is sent but not allowed, and then neither is the count of the
                // rows not sent, which it sets too.
                var countWritten = written.HoldsCount(rows.Count);
                var allowed = new List<string>();
                var own = kept == rows.Count ? withheldWhole : withheld;
                if (!countWritten)
                {
                    allowed.Add(Figures.Count(rows.Count));
                }

                for (var r = 0; r < kept; r++)
                {
                    for (var i = 0; i < kinds.Length; i++)
                    {
                        if (cleaned[r][i] is not { Length: > 0 } value || own[r][i])
                        {
                            continue;
                        }

                        (kinds[i].Kind is StoreKind.Name or StoreKind.Description ? names : allowed).Add(value);
                    }
                }

                if (rows.Count > kept && !countWritten && !written.HoldsCount(rows.Count - kept))
                {
                    allowed.Add(Figures.Count(rows.Count - kept));
                }

                if (middleHalf is not null)
                {
                    allowed.Add(middleHalf);
                }

                return new StoreQueryRun(sql, json, names, allowed, null, took);
            }
        }

        return Error(sql, "the result is too large", took);
    }

    /// <summary>
    /// Whether a computed value may be one the query wrote: its size, as SQLite gave it or as it is rounded to be sent,
    /// equal to one of <paramref name="written"/>, or any value of a query that joins text; the outer <c>ORDER BY</c>'s
    /// counted unless <paramref name="sentWhole"/> (<see cref="QueryNumbers.WrittenNumbers.Holds"/>).
    /// </summary>
    private static bool IsWritten(object? raw, string cleaned, QueryNumbers.WrittenNumbers written, bool sentWhole) =>
        (raw is long or double && written.Holds(Convert.ToDouble(raw, CultureInfo.InvariantCulture), sentWhole))
        || NumberCheck.Numbers(cleaned).Any(n => written.Holds((double)n, sentWhole));

    /// <summary>
    /// A value cleaned by its kind: a name as a <see cref="GameName"/> is, a key, word or date as it is, and a figure
    /// rounded by its unit; null for a null value, and for text in a computed column, which is refused.
    /// </summary>
    internal static string? Clean(object? value, StoreColumn kind, bool computed)
    {
        switch (value)
        {
            case null:
                return null;
            case string text:
                return kind.Kind == StoreKind.Figure && computed ? null
                    : kind.Kind == StoreKind.Description ? GameText.Clean(text, GameText.LongestDescription)
                    : SpokenText.Name(text);
        }

        var number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
        return kind.Kind switch
        {
            StoreKind.Figure => kind.Unit switch
            {
                StoreUnit.Aeuc => Figures.Aeuc(number),
                StoreUnit.Hours => Figures.Hours(number),
                StoreUnit.Share => Figures.Share(number),
                StoreUnit.Kilometres => Figures.Kilometres(number * 1000),
                StoreUnit.Degrees => Figures.Degrees(number, 1),
                StoreUnit.DegreesWhole => Figures.Degrees(number, 0),
                StoreUnit.BeatsPerMinute => Figures.BeatsPerMinute(number),
                StoreUnit.Scu => Figures.Scu(number),
                StoreUnit.Points => Figures.Points(number),
                StoreUnit.KilometresPerSecond => Figures.KilometresPerSecond(number),
                StoreUnit.Seconds => Figures.Seconds(number),
                StoreUnit.Minutes => Figures.Minutes(number),
                StoreUnit.Times => Figures.Times(number),
                _ => Figures.Count((long)Math.Round(number, MidpointRounding.AwayFromZero)),
            },
            _ => Convert.ToString(value, CultureInfo.InvariantCulture),
        };
    }

    /// <summary>
    /// Whether the rows sent hold a quartile: a computed value equal to one <c>percentile_cont</c> gave as the query ran,
    /// or a value of <c>routes</c>' low or high (<see cref="QueryViews.QuartileColumns"/>).
    /// </summary>
    private static bool HoldsQuartiles(QueryRows rows, List<string?[]> cleaned, int kept)
    {
        for (var r = 0; r < kept; r++)
        {
            for (var i = 0; i < rows.Columns.Count; i++)
            {
                if (cleaned[r][i] is null)
                {
                    continue;
                }

                if (rows.Columns[i].Origin is { } origin
                    ? QueryViews.QuartileColumns.Contains($"{origin.Database}.{origin.Table}.{origin.Column}")
                    : rows.Rows[r][i] is double value && rows.Quartiles is { } quartiles && quartiles.Contains(value))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Whether a spread had too few rows where the result shows it: <c>percentile_cont</c> gave null over one to three
    /// values as the query ran, and a computed value of the rows sent is null.
    /// </summary>
    private static bool ShowsTooFew(QueryRows rows, int kept) =>
        rows.TooFew && rows.Rows.Take(kept).Any(row => rows.Columns.Select((c, i) => c.Origin is null && row[i] is null).Any(n => n));

    /// <summary>
    /// The result as JSON: its columns, the first <paramref name="kept"/> rows, the count of all, how many more there
    /// are, the spread in words when it holds quartiles, and the note when a spread had too few rows.
    /// </summary>
    private static byte[] Json(IReadOnlyList<QueryColumn> columns, List<string?[]> rows, int kept, int count, string? middleHalf, string? note)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteStartArray("columns");
            foreach (var column in columns)
            {
                writer.WriteStringValue(SpokenText.Name(column.Name));
            }

            writer.WriteEndArray();
            writer.WriteStartArray("rows");
            foreach (var row in rows.Take(kept))
            {
                writer.WriteStartArray();
                foreach (var value in row)
                {
                    if (value is null)
                    {
                        writer.WriteNullValue();
                    }
                    else
                    {
                        writer.WriteStringValue(value);
                    }
                }

                writer.WriteEndArray();
            }

            writer.WriteEndArray();
            writer.WriteString("count", Figures.Count(count));
            if (count > kept)
            {
                writer.WriteString("more", Figures.Count(count - kept));
            }

            if (middleHalf is not null)
            {
                writer.WriteString("middle_half", middleHalf);
            }

            if (note is not null)
            {
                writer.WriteString("note", note);
            }

            writer.WriteEndObject();
        }

        return buffer.WrittenSpan.ToArray();
    }
}
