namespace Mags.Voice.Llm;

/// <summary>A closed run's activity, as the briefing's session part words it.</summary>
public enum SessionActivity
{
    Contract,
    Trade,
    Mining,
    Salvage,
}

/// <summary>Which way a closed run's profit went, as the <c>runs</c> view's <c>outcome</c> says it.</summary>
public enum SessionOutcome
{
    Profit,
    Loss,
    Even,
}

/// <summary>Why a ship was lost, as the <c>losses</c> view's <c>reason</c> says it.</summary>
public enum SessionLossReason
{
    Combat,
    Collision,
    SelfDestruct,
    Boundary,
    CriticalFailure,
    Other,
}

/// <summary>
/// The last run closed this session: its activity and ship, and which way its profit went, with no figure and no
/// faction, since a bounty faction's name pulled commands off course (#712).
/// </summary>
/// <param name="Ship">The ship it was flown in, as the ledger names its class; null for none.</param>
public sealed record SessionRun(SessionActivity Activity, GameName? Ship, SessionOutcome Outcome);

/// <summary>The last ship lost this session: its class and why, with no figure.</summary>
/// <param name="Ship">The ship's class, as the ledger names it; null when the log named none.</param>
/// <param name="Reason">Why, as a fixed word; null when the log gave none.</param>
public sealed record SessionLoss(GameName? Ship, SessionLossReason? Reason);

/// <summary>
/// What has happened this session, for the briefing (docs/voice-llm-briefing.md "This Session"): the last run closed
/// and which way it went, the last stop, the last ship lost and whether the player died, each since they joined the
/// server, from the ledger and the log. Every name is the game's developers' own (GAME-16), and none of it is a figure.
/// </summary>
/// <param name="LastRun">The last run closed this session; null for none.</param>
/// <param name="LastStop">The last stop arrived at this session, only as the store of places names it; null for none.</param>
/// <param name="Loss">The last ship lost this session; null for none.</param>
/// <param name="Died">Whether the log's death line came this session.</param>
public sealed record SessionEvents(SessionRun? LastRun, GameName? LastStop, SessionLoss? Loss, bool Died)
{
    /// <summary>Nothing happened yet: a session just joined.</summary>
    public static SessionEvents None { get; } = new(null, null, null, false);

    /// <summary>
    /// Every name the session's part sends beside <paramref name="place"/>, which the number check reads as names, as it
    /// reads the briefing's others: the last stop only where its line is written (<see cref="SessionTable.Lines"/>).
    /// </summary>
    public IReadOnlyList<string> Names(GameName? place) =>
        [.. new[] { LastRun?.Ship?.Text, LastStop == place ? null : LastStop?.Text, Loss?.Ship?.Text }.OfType<string>()];
}

/// <summary>
/// The fixed words of the briefing's session part (docs/voice-llm-briefing.md "This Session"): each line starts with
/// words of the code's own and each name is in quotes, so that the model reads it as data. It holds no number.
/// </summary>
public static class SessionTable
{
    /// <summary>How the line of the last run starts.</summary>
    public const string LastRun = "This session's last run: ";

    /// <summary>How the line of the last stop starts.</summary>
    public const string LastStop = "Last stop this session: ";

    /// <summary>How the line of a ship lost starts.</summary>
    public const string Lost = "Ship lost this session: ";

    /// <summary>The line that says the player died this session.</summary>
    public const string Died = "The player died this session.";

    /// <summary>
    /// The longest the session's lines can be: three names of 64 characters, each with its words, quotes and stops,
    /// about 100 tokens.
    /// </summary>
    public const int Longest = 400;

    /// <summary>Each activity as a run of it is named.</summary>
    public static IReadOnlyDictionary<SessionActivity, string> Activities { get; } = new Dictionary<SessionActivity, string>
    {
        [SessionActivity.Contract] = "a contract",
        [SessionActivity.Trade] = "a trade run",
        [SessionActivity.Mining] = "mining",
        [SessionActivity.Salvage] = "salvage",
    };

    /// <summary>Each outcome as the line ends with it.</summary>
    public static IReadOnlyDictionary<SessionOutcome, string> Outcomes { get; } = new Dictionary<SessionOutcome, string>
    {
        [SessionOutcome.Profit] = "closed in profit",
        [SessionOutcome.Loss] = "closed at a loss",
        [SessionOutcome.Even] = "closed even",
    };

    /// <summary>Each reason as the loss's line ends with it.</summary>
    public static IReadOnlyDictionary<SessionLossReason, string> Reasons { get; } = new Dictionary<SessionLossReason, string>
    {
        [SessionLossReason.Combat] = "in combat",
        [SessionLossReason.Collision] = "in a collision",
        [SessionLossReason.SelfDestruct] = "by self-destruct",
        [SessionLossReason.Boundary] = "past the boundary",
        [SessionLossReason.CriticalFailure] = "to a critical failure",
        [SessionLossReason.Other] = "to another cause",
    };

    /// <summary>
    /// The session's lines, in order: the last run, the last stop, a ship lost and a death, each only when known; the
    /// last stop left out where it is <paramref name="place"/>, since the line of where already names it. Null when none is.
    /// </summary>
    /// <param name="place">The place the briefing says the player is at; null for none.</param>
    internal static string? Lines(SessionEvents? session, GameName? place)
    {
        if (session is null)
        {
            return null;
        }

        var lines = new List<string>();
        if (session.LastRun is { } run)
        {
            var line = LastRun + Activities[run.Activity];
            if (run.Ship is { } ship)
            {
                line += $" aboard {Quoted(ship)}";
            }

            lines.Add(line + ", " + Outcomes[run.Outcome] + ".");
        }

        if (session.LastStop is { } stop && stop != place)
        {
            lines.Add(LastStop + Quoted(stop) + ".");
        }

        if (session.Loss is { } loss)
        {
            var line = Lost + (loss.Ship is { } ship ? Quoted(ship) : "a ship");
            lines.Add(line + (loss.Reason is { } reason ? ", " + Reasons[reason] : string.Empty) + ".");
        }

        if (session.Died)
        {
            lines.Add(Died);
        }

        return lines.Count == 0 ? null : string.Join(" ", lines);
    }

    /// <summary>A name in double quotes, any double quote of its own made single, so that it can't close them.</summary>
    private static string Quoted(string text) => $"\"{text.Replace('"', '\'')}\"";
}
