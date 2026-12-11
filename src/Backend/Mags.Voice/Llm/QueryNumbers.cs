using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Mags.Voice.Llm;

/// <summary>
/// The numbers a query's SQL writes itself (docs/crew-member-query.md), so that a computed column's value equal to one is not
/// allowed by its result in <c>measure-llm</c>'s number check (docs/voice-llm-checking.md "Checking the Answer"): <c>SELECT 50000 AS profit_auec</c> passes
/// no figure the model worked out. A small reader, not a parser: it skips the comments and the bare names (<c>t1</c>), and reads every number literal, decimal with its
/// fraction, exponent and digit separators (<c>50_000</c>, <c>5e4</c>) or hexadecimal (<c>0xC350</c>), and every number
/// in a string, a quoted name or a blob's text (<c>X'3530303030'</c> is <c>'50000'</c>), since SQLite turns a text's
/// leading number into a value (<c>CAST('50000' AS INTEGER)</c>). A date or month in the tools' form in a string counts
/// as its year alone, the only part of it SQLite turns into a value, so that a count of 3 filtered on
/// <c>'2026-12-03'</c> is still allowed. A lone 0 as the last argument of <c>COALESCE</c> or <c>IFNULL</c>, in any
/// case and at any depth (<c>COALESCE(SUM(x), 0)</c>), is left out, since it picks no row and stands for "none",
/// so that a total of 0 over no rows is still allowed (#707); any other fallback, and a 0 anywhere else, still
/// counts. The argument before it is not read, so <c>COALESCE(NULL, 0)</c>'s 0 is left out too. A literal straight after the outer select's <c>LIMIT</c> or <c>OFFSET</c>, or
/// after the comma of <c>LIMIT 10, 5</c>, is left out, since it bounds the rows sent and is never a value of the result,
/// so that a computed count of 5 under <c>LIMIT 5</c> is still allowed. It is kept apart, in
/// <see cref="WrittenNumbers.Bounds"/>, since it sets the result's row count when it cuts the result. One in brackets stays in, since a subquery's
/// <c>LIMIT</c> sets what its outer select counts, and so does one beside an arithmetic operator. The numbers and joins
/// of the outer select's <c>ORDER BY</c>, from its <c>BY</c> to its <c>LIMIT</c> or the end, brackets and all, are kept
/// apart, in <see cref="WrittenNumbers.Ordered"/> (#552): they set only the rows' order when every row is sent and the
/// outer select has no <c>LIMIT</c>, and otherwise pick which rows are sent, and so can choose a value. Its dates are
/// no input of the call, and its arithmetic is named as anywhere else. A subquery's or a window's <c>ORDER BY</c> is in
/// brackets and stays in. Each is kept by its size, without its sign, since a minus before it is the
/// query's arithmetic. A query that joins text with <c>||</c> outside its strings and comments can build a number from
/// pieces (<c>CAST('5' || '0000' AS INTEGER)</c>), so its <see cref="WrittenNumbers.Joins"/> withholds every computed
/// value. It also gives what the number check allows as the call's inputs (#428): the outer select's <c>LIMIT</c> when it
/// is one bare literal, and each date or month the SQL writes in a string, whole.
/// </summary>
internal static partial class QueryNumbers
{
    /// <summary>The numbers a query writes, by size, and whether it joins text, which withholds every computed value.</summary>
    /// <param name="Arithmetic">
    /// Whether an arithmetic operator (<c>+</c>, <c>-</c>, <c>*</c>, <c>/</c>, <c>%</c>) stands beside a number the query
    /// wrote, outside its strings and comments: arithmetic the guards can't see (docs/crew-member-query.md), which <c>measure-llm</c>
    /// names, and nothing refuses. A minus before a number with no value before it is its sign, not arithmetic.
    /// </param>
    /// <param name="Bounds">The literals straight after the outer select's <c>LIMIT</c> or <c>OFFSET</c>, left out of <paramref name="Sizes"/>.</param>
    /// <param name="CountChosen">
    /// Whether the outer select's bound lets the query set its row count to any number: a bound other than bare literals
    /// (<c>LIMIT 100 + 50</c>, <c>LIMIT length('…')</c>, <c>LIMIT -1</c>), or an offset other than 0, by <c>OFFSET</c>
    /// or the first number of <c>LIMIT 10, 5</c>, since the count is then the rows less a number the query chose.
    /// </param>
    /// <param name="Limit">
    /// The outer select's <c>LIMIT</c> when it is one bare literal of a whole number, with nothing else in its bound (no
    /// <c>OFFSET</c>, no comma, no sign or arithmetic), so that the number check may allow it as an input of the call
    /// (#428); null otherwise.
    /// </param>
    /// <param name="Dates">
    /// The dates and months in the tools' form (<c>YYYY-MM-DD</c>, <c>YYYY-MM</c>) the SQL writes in its single-quoted
    /// strings, outside its comments, each whole and each one of the calendar's, so that the number check may allow them
    /// as inputs of the call (#428). A quoted name's or a blob's are not among them.
    /// </param>
    internal sealed record WrittenNumbers(HashSet<double> Sizes, HashSet<double> Bounds, bool Joins, bool Arithmetic, bool CountChosen, long? Limit, HashSet<string> Dates)
    {
        /// <summary>The numbers the outer select's <c>ORDER BY</c> writes, left out of <see cref="Sizes"/>.</summary>
        public HashSet<double> Ordered { get; init; } = [];

        /// <summary>Whether the outer select's <c>ORDER BY</c> joins text, left out of <see cref="Joins"/>.</summary>
        public bool OrderingJoins { get; init; }

        /// <summary>Whether the outer select has a <c>LIMIT</c>, which with its <c>ORDER BY</c> picks the rows sent.</summary>
        public bool Bounded { get; init; }

        /// <summary>
        /// Whether a computed value of this size may be one the query wrote. The outer <c>ORDER BY</c>'s numbers and
        /// joins count too unless <paramref name="sentWhole"/> and the outer select has no <c>LIMIT</c>, since only
        /// then does the order pick no row (#552): <c>ORDER BY abs(x - 50000) LIMIT 1</c> chooses 50,000.
        /// </summary>
        public bool Holds(double value, bool sentWhole = false) =>
            Joins || Sizes.Contains(Math.Abs(value))
            || ((!sentWhole || Bounded) && (OrderingJoins || Ordered.Contains(Math.Abs(value))));

        /// <summary>
        /// Whether a row count of the result, all of it or the rows not sent, may be one the query chose: equal to a
        /// number it wrote, its outer <c>LIMIT</c> and <c>OFFSET</c> included, since a bound that cuts the result is its
        /// count, or any count under a bound <see cref="CountChosen"/> marks. The outer <c>ORDER BY</c> sets no count.
        /// </summary>
        public bool HoldsCount(long count) => CountChosen || Joins || Sizes.Contains(count) || Bounds.Contains(count);
    }

    /// <summary>A number in text, as SQLite reads a text's leading number: digits, a fraction and an exponent.</summary>
    [GeneratedRegex(@"(?:[0-9]+(?:\.[0-9]*)?|\.[0-9]+)(?:[eE][+\-]?[0-9]+)?", RegexOptions.CultureInvariant)]
    private static partial Regex Number();

    /// <summary>A date or month in the tools' form, standing alone, as <see cref="NumberCheck"/> reads one.</summary>
    [GeneratedRegex(@"(?<![0-9-])([0-9]{4})-[0-9]{2}(?:-[0-9]{2})?(?![0-9]|-[0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex DateOrMonth();

    /// <summary>
    /// The size of every number the SQL writes, outside its comments, whether it joins text with <c>||</c>, and whether
    /// an arithmetic operator stands beside one of its number literals.
    /// </summary>
    public static WrittenNumbers Of(string sql)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var numbers = new HashSet<double>();
        var bounds = new HashSet<double>();
        var joins = false;
        var arithmetic = false;
        var countChosen = false;
        var dates = new HashSet<string>(StringComparer.Ordinal);

        // Whether the outer select's LIMIT has been read: what follows it is its bound, which must be bare literals.
        var limited = false;

        // How many things the outer bound holds, and the literal straight after LIMIT, a bare limit when it is the only one.
        var boundParts = 0;
        double? limitLiteral = null;

        // The last two things read outside comments and white space: a value ('v'), or an operator's own character.
        var last = '\0';
        var beforeLast = '\0';
        void Read(char what) => (beforeLast, last) = (last, what);

        // What was read last outside comments and white space, as the SQL writes it: LIMIT, a name, a quoted text.
        var lastWord = string.Empty;

        // How deep in brackets the reader is: 0 is the outer select, the only one whose LIMIT bounds the rows sent.
        var depth = 0;

        // For each bracket open, whether it holds the arguments of COALESCE or IFNULL, whose lone last 0 is no number written.
        var opens = new Stack<bool>();

        // Whether the reader is in the outer select's ORDER BY, from its BY to its LIMIT or the end: its numbers and joins
        // are kept apart, since they choose a value only where a bound picks the rows, and its dates are no input.
        var ordering = false;
        var ordered = new HashSet<double>();
        var orderingJoins = false;
        var orderingDates = new HashSet<string>(StringComparer.Ordinal);

        var i = 0;
        while (i < sql.Length)
        {
            var c = sql[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            if (c == '|' && At(sql, i + 1) == '|')
            {
                joins |= !ordering;
                orderingJoins |= ordering;
                Read('|');
                i += 2;
                continue;
            }

            if (char.IsAsciiDigit(c) || (c == '.' && char.IsAsciiDigit(At(sql, i + 1))))
            {
                // A literal straight after the outer select's LIMIT or OFFSET, or after the comma of LIMIT 10, 5, bounds
                // the rows sent. A subquery's sets what its outer select counts, so it stays in.
                var bound = depth == 0
                    && ((last == 'k' && BoundWords.Contains(lastWord)) || (last == ',' && beforeLast == 'b'));
                var before = last is '+' or '*' or '/' or '%' || (last == '-' && beforeLast is 'v' or 'b');
                var found = new HashSet<double>();
                i = Literal(sql, i, found);
                var next = NextSignificant(sql, i);

                // A lone 0 as COALESCE's or IFNULL's last argument picks no row and stands for "none", which is what
                // the books hold, so a total of 0 over no rows stays allowed (#707).
                var fallback = last == ',' && At(sql, next) == ')' && opens.Count > 0 && opens.Peek()
                    && found.Count == 1 && found.Contains(0);
                if (!bound && !fallback)
                {
                    // The outer ORDER BY ends at the LIMIT, so none of its literals is a bound.
                    (ordering ? ordered : numbers).UnionWith(found);
                }

                var after = At(sql, next) is '+' or '*' or '%'
                    || (At(sql, next) == '-' && At(sql, next + 1) != '-')
                    || (At(sql, next) == '/' && At(sql, next + 1) != '*');
                arithmetic |= before || after;

                // A bound in arithmetic may be a value's piece, so it counts as written.
                if (bound)
                {
                    (after ? numbers : bounds).UnionWith(found);
                }

                // In the outer bound, a number in arithmetic sets the count, and so does an offset other than 0.
                var offset = bound
                    && (lastWord.Equals("offset", StringComparison.OrdinalIgnoreCase) || At(sql, next) == ',');
                countChosen |= depth == 0 && limited
                    && (!bound || before || after || (offset && found.Any(n => n != 0)));

                if (depth == 0 && limited)
                {
                    boundParts++;
                    if (bound && last == 'k' && lastWord.Equals("limit", StringComparison.OrdinalIgnoreCase) && found.Count == 1)
                    {
                        limitLiteral = found.Single();
                    }
                }

                Read(bound && !after ? 'b' : 'v');
                continue;
            }

            if (c == '-' && At(sql, i + 1) == '-')
            {
                i = sql.IndexOf('\n', i) is var end and >= 0 ? end + 1 : sql.Length;
                continue;
            }

            if (c == '/' && At(sql, i + 1) == '*')
            {
                i = sql.IndexOf("*/", i + 2, StringComparison.Ordinal) is var end and >= 0 ? end + 2 : sql.Length;
                continue;
            }

            var outer = depth == 0;
            depth += c == '(' ? 1 : c == ')' ? -1 : 0;
            var start = i;
            var wordBefore = last is 'k' or 'v' ? lastWord : string.Empty;
            i = ordering ? Other(sql, i, ordered, orderingDates) : Other(sql, i, numbers, dates);
            lastWord = sql[start..i];
            if (c == '(')
            {
                opens.Push(Fallbacks.Contains(wordBefore));
            }
            else if (c == ')' && opens.Count > 0)
            {
                opens.Pop();
            }

            // The outer ORDER BY runs to its LIMIT or the end; a subquery's, or a window's, is in brackets and stays in.
            ordering = outer
                ? (ordering && !lastWord.Equals("limit", StringComparison.OrdinalIgnoreCase) && c != ';')
                    || (wordBefore.Equals("order", StringComparison.OrdinalIgnoreCase) && lastWord.Equals("by", StringComparison.OrdinalIgnoreCase))
                : ordering;

            // In the outer bound, anything but its literals, OFFSET, the comma and the end sets the count.
            countChosen |= outer && limited && !BoundWords.Contains(lastWord) && c is not (',' or ';');
            boundParts += outer && limited && c != ';' ? 1 : 0;
            limited |= outer && lastWord.Equals("limit", StringComparison.OrdinalIgnoreCase);

            Read(IsNameCharacter(c) ? (Keywords.Contains(lastWord) ? 'k' : 'v')
                : c is '\'' or '"' or '`' or '[' or ')' ? 'v'
                : c);
        }

        // A bare limit is a whole number: one with a fraction, or too large to count, allows nothing.
        long? limit = boundParts == 1 && limitLiteral is { } literal && literal == Math.Floor(literal) && literal <= long.MaxValue
            ? (long)literal
            : null;
        return new WrittenNumbers(numbers, bounds, joins, arithmetic, countChosen, limit, dates)
        {
            Ordered = ordered,
            OrderingJoins = orderingJoins,
            Bounded = limited,
        };
    }

    /// <summary>The words after which a minus is a number's sign, not arithmetic: <c>SELECT -5</c>, <c>WHEN x THEN -1</c>.</summary>
    private static readonly HashSet<string> Keywords = new(
        ["select", "where", "and", "or", "not", "when", "then", "else", "case", "limit", "offset", "by", "on", "in", "is", "like", "between", "having", "as", "distinct", "all"],
        StringComparer.OrdinalIgnoreCase);

    /// <summary>The words whose number bounds the rows and is never a value of the result.</summary>
    private static readonly HashSet<string> BoundWords = new(["limit", "offset"], StringComparer.OrdinalIgnoreCase);

    /// <summary>The functions whose lone last 0 stands for "none" and is no number the query wrote.</summary>
    private static readonly HashSet<string> Fallbacks = new(["coalesce", "ifnull"], StringComparer.OrdinalIgnoreCase);

    /// <summary>Where the next thing after white space and comments starts.</summary>
    private static int NextSignificant(string sql, int i)
    {
        while (i < sql.Length)
        {
            if (char.IsWhiteSpace(sql[i]))
            {
                i++;
            }
            else if (sql[i] == '-' && At(sql, i + 1) == '-')
            {
                i = sql.IndexOf('\n', i) is var end and >= 0 ? end + 1 : sql.Length;
            }
            else if (sql[i] == '/' && At(sql, i + 1) == '*')
            {
                i = sql.IndexOf("*/", i + 2, StringComparison.Ordinal) is var end and >= 0 ? end + 2 : sql.Length;
            }
            else
            {
                return i;
            }
        }

        return i;
    }

    /// <summary>
    /// Reads one thing that is neither a number literal, a comment nor white space: a blob, a quoted text or name, a
    /// bare name or one character; returns where it ends.
    /// </summary>
    private static int Other(string sql, int i, HashSet<double> numbers, HashSet<string> dates)
    {
        var c = sql[i];
        if (c is 'x' or 'X' && At(sql, i + 1) == '\'' && (i == 0 || !IsNameCharacter(sql[i - 1])))
        {
            var end = Quoted(sql, i + 1, '\'', out var hex);
            InText(Blob(hex), numbers, null);
            return end;
        }

        // Only a string's dates are what the query asked for: a quoted name's or a blob's are allowed nothing.
        if (c is '\'' or '"' or '`')
        {
            var end = Quoted(sql, i, c, out var text);
            InText(text, numbers, c == '\'' ? dates : null);
            return end;
        }

        if (c == '[')
        {
            var end = sql.IndexOf(']', i + 1) is var close and >= 0 ? close : sql.Length;
            InText(sql[(i + 1)..end], numbers, null);
            return Math.Min(end + 1, sql.Length);
        }

        if (IsNameCharacter(c))
        {
            // A bare name, digits and all: t1 holds no number.
            while (i < sql.Length && IsNameCharacter(sql[i]))
            {
                i++;
            }

            return i;
        }

        return i + 1;
    }

    private static char At(string text, int index) => index < text.Length ? text[index] : '\0';

    private static bool IsNameCharacter(char c) => char.IsLetterOrDigit(c) || c is '_' or '$';

    /// <summary>A quoted text from its opening quote, a doubled quote standing for one; returns where it ends.</summary>
    private static int Quoted(string sql, int open, char quote, out string text)
    {
        var builder = new StringBuilder();
        var i = open + 1;
        while (i < sql.Length)
        {
            if (sql[i] == quote)
            {
                if (At(sql, i + 1) != quote)
                {
                    text = builder.ToString();
                    return i + 1;
                }

                i++;
            }

            builder.Append(sql[i]);
            i++;
        }

        text = builder.ToString();
        return sql.Length;
    }

    /// <summary>A blob's hexadecimal digits as the text SQLite would read them as, each pair one byte of UTF-8.</summary>
    private static string Blob(string hex)
    {
        var bytes = new byte[hex.Length / 2];
        for (var b = 0; b < bytes.Length; b++)
        {
            if (!byte.TryParse(hex.AsSpan(b * 2, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out bytes[b]))
            {
                return string.Empty;
            }
        }

        return Encoding.UTF8.GetString(bytes);
    }

    /// <summary>
    /// The numbers in a text: each date or month as its year, and every other number; and into <paramref name="dates"/>,
    /// when given, each date or month whole that is one of the calendar's.
    /// </summary>
    private static void InText(string text, HashSet<double> numbers, HashSet<string>? dates)
    {
        foreach (Match date in DateOrMonth().Matches(text))
        {
            numbers.Add(double.Parse(date.Groups[1].ValueSpan, CultureInfo.InvariantCulture));
            if (dates is not null && DateOnly.TryParseExact(date.Value, ["yyyy-MM-dd", "yyyy-MM"], CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            {
                dates.Add(date.Value);
            }
        }

        foreach (Match number in Number().Matches(DateOrMonth().Replace(text, " ")))
        {
            Add(number.Value, numbers);
        }
    }

    /// <summary>A number literal of the SQL from its first character; returns where it ends.</summary>
    private static int Literal(string sql, int start, HashSet<double> numbers)
    {
        var i = start;
        if (sql[i] == '0' && At(sql, i + 1) is 'x' or 'X')
        {
            i += 2;
            var hex = new StringBuilder();
            while (i < sql.Length && (char.IsAsciiHexDigit(sql[i]) || sql[i] == '_'))
            {
                if (sql[i] != '_')
                {
                    hex.Append(sql[i]);
                }

                i++;
            }

            if (ulong.TryParse(hex.ToString(), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value))
            {
                // SQLite reads a hexadecimal literal as a 64-bit two's complement integer.
                numbers.Add(Math.Abs((double)unchecked((long)value)));
            }

            return i;
        }

        var written = new StringBuilder();
        while (i < sql.Length && (char.IsAsciiDigit(sql[i]) || sql[i] is '_' or '.'
            || (sql[i] is 'e' or 'E' && (char.IsAsciiDigit(At(sql, i + 1)) || (At(sql, i + 1) is '+' or '-' && char.IsAsciiDigit(At(sql, i + 2)))))
            || (sql[i] is '+' or '-' && written.Length > 0 && written[^1] is 'e' or 'E')))
        {
            if (sql[i] != '_')
            {
                written.Append(sql[i]);
            }

            i++;
        }

        Add(written.ToString(), numbers);
        return i;
    }

    private static void Add(string written, HashSet<double> numbers)
    {
        if (double.TryParse(written, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value))
        {
            numbers.Add(Math.Abs(value));
        }
    }
}
