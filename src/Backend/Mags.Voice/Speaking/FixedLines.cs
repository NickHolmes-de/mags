using Mags.Text;
using Mags.Voice.Phrases;

namespace Mags.Voice.Speaking;

/// <summary>
/// Every fixed thing the app says, as a line of its own (docs/voice.md "The Fixed Lines"): what the player is shown
/// back, the callouts and the app's own phrases. A number is part of a line's words, written out, and a test checks
/// that no line holds a digit.
/// </summary>
public static class FixedLines
{
    // The lines' names, so that the code names a line by a constant and never by a string of its own.
    public const string SayAgain = "say_again";
    public const string NoKey = "no_key";
    public const string NoAnswer = "no_answer";
    public const string AnswersPaused = "answers_paused";
    public const string CommandOnItsOwn = "command_on_its_own";
    public const string NoFocus = "no_focus";
    public const string NotBound = "not_bound";
    public const string Refused = "refused";
    public const string NoGame = "no_game";
    public const string OnlyFirstThree = "only_first_three";
    public const string TooLong = "too_long";
    public const string CantMute = "cant_mute";
    public const string Cancelled = "cancelled";
    public const string HydrogenTenMinutes = "hydrogen_ten_minutes";
    public const string HydrogenFiveMinutes = "hydrogen_five_minutes";
    public const string HydrogenTwoMinutes = "hydrogen_two_minutes";
    public const string HydrogenNotEnough = "hydrogen_not_enough";
    public const string HydrogenTight = "hydrogen_tight";
    public const string QuantumNotEnough = "quantum_not_enough";
    public const string QuantumTight = "quantum_tight";
    public const string CalloutsMuted = "callouts_muted";
    public const string CalloutsOn = "callouts_on";

    /// <summary>The start of a destructive command's question's name, known only here.</summary>
    private const string QuestionPrefix = "confirm_";

    public static IReadOnlyList<FixedLine> All { get; } =
    [
        // What the player is shown back (docs/voice-callouts.md "What the Player Is Shown").
        new(SayAgain, "Say again."),
        new(NoKey, "No key for answers."),
        new(NoAnswer, "No answer came."),
        new(AnswersPaused, "Answers are paused for now."),
        new(CommandOnItsOwn, "Say the command on its own."),
        new(NoFocus, "The game needs the focus."),
        new(NotBound, "That command has no key."),
        new(Refused, "The game refused that."),
        new(NoGame, "The game isn't running."),
        new(OnlyFirstThree, "Only the first three."),
        new(TooLong, "Too long."),
        new(CantMute, "Can't mute the chat."),
        new(Cancelled, "Cancelled."),
        .. PhraseTable.Commands.Where(p => p.Destructive).Select(p => new FixedLine(Question(p), $"{Sentence.Capital(p.Phrase)}? Say confirm.")),

        // The callouts (docs/voice-callouts.md "The Callouts").
        new(HydrogenTenMinutes, "Hydrogen for ten minutes at this burn."),
        new(HydrogenFiveMinutes, "Hydrogen for five minutes at this burn."),
        new(HydrogenTwoMinutes, "Hydrogen for two minutes at this burn."),
        new(HydrogenNotEnough, "Not enough hydrogen for this trip."),
        new(HydrogenTight, "Hydrogen is tight for this trip."),
        new(QuantumNotEnough, "Not enough quantum fuel for this trip."),
        new(QuantumTight, "Quantum fuel is tight for this trip."),

        // The app's own phrases (docs/voice-callouts.md "The App's Own Phrases").
        new(CalloutsMuted, "Callouts muted."),
        new(CalloutsOn, "Callouts on."),
    ];

    /// <summary>The line of a name, or null when the table has none.</summary>
    public static FixedLine? Find(string name) => All.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.Ordinal));

    /// <summary>The name of a destructive command's question, such as <c>confirm_eject</c>.</summary>
    public static string Question(FixedPhrase command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return QuestionPrefix + command.Name;
    }
}
