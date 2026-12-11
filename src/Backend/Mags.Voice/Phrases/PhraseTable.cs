namespace Mags.Voice.Phrases;

/// <summary>
/// The fixed phrases, the confirmations and the app's own phrases, as the tables of docs/voice-commands.md and
/// docs/voice-callouts.md list them, in one place in the code so that a test checks every action is in the bindings
/// table and every phrase and variant is unique once normalised (docs/voice-commands.md "The Fixed Phrases"). A phrase
/// is added only with its reason in its document's table.
/// </summary>
public static class PhraseTable
{
    /// <summary>
    /// The actions that are destructive wherever they appear (docs/voice-commands.md "Destructive Actions").
    /// </summary>
    public static IReadOnlySet<string> DestructiveActions { get; } =
        new HashSet<string>(StringComparer.Ordinal) { "v_eject", "v_self_destruct", "v_emergency_exit", "force_respawn" };

    /// <summary>The fixed phrases, in the order of docs/voice-commands.md "The First List".</summary>
    public static IReadOnlyList<FixedPhrase> Commands { get; } =
    [
        new("deploy landing gear", ["gear down", "landing gear down"], "spaceship_movement", "v_deploy_landing_system"),
        new("retract landing gear", ["gear up", "landing gear up"], "spaceship_movement", "v_retract_landing_system"),
        new("toggle landing gear", ["landing gear"], "spaceship_movement", "v_toggle_landing_system"),
        new("enable vtol", ["vtol on"], "spaceship_movement", "v_vtol_on"),
        new("disable vtol", ["vtol off"], "spaceship_movement", "v_vtol_off"),
        new("toggle vtol", ["vtol"], "spaceship_movement", "v_vtol_toggle"),
        new("request landing", ["request landing permission"], "spaceship_movement", "v_atc_request"),
        new("open the doors", ["open doors", "open all doors"], "spaceship_general", "v_open_all_doors"),
        new("close the doors", ["close doors", "close all doors"], "spaceship_general", "v_close_all_doors"),
        new("lock the doors", ["lock doors", "lock all doors"], "spaceship_general", "v_lock_all_doors"),
        new("unlock the doors", ["unlock doors", "unlock all doors"], "spaceship_general", "v_unlock_all_doors"),
        new("lights on", ["headlights on"], "lights_controller", "v_lights_on"),
        new("lights off", ["headlights off"], "lights_controller", "v_lights_off"),
        new("toggle lights", ["lights", "headlights"], "lights_controller", "v_lights"),
        new("launch decoys", ["decoys", "flares"], "spaceship_defensive", "v_weapon_countermeasure_decoy_launch"),
        new("all countermeasures", [], "spaceship_defensive", "v_weapon_countermeasure_decoy_launch_panic"),
        new("deploy noise", ["noise", "chaff"], "spaceship_defensive", "v_weapon_countermeasure_noise_launch"),
        new("eject", ["punch out"], "seat_general", "v_eject", Destructive: true),
        new("self destruct", ["initiate self destruct"], "spaceship_general", "v_self_destruct", Destructive: true),
    ];

    /// <summary>The confirmation and its cancel (docs/voice-commands.md "Destructive Actions").</summary>
    public static IReadOnlyList<WholePhrase> Confirmations { get; } =
    [
        new("confirm", ["confirmed"], WholePhraseKind.Confirm),
        new("cancel", [], WholePhraseKind.Cancel),
    ];

    /// <summary>The app's own phrases (docs/voice-callouts.md "The App's Own Phrases").</summary>
    public static IReadOnlyList<WholePhrase> AppPhrases { get; } =
    [
        new("mute callouts", ["quiet", "be quiet"], WholePhraseKind.MuteCallouts),
        new("callouts on", ["unmute callouts"], WholePhraseKind.CalloutsOn),
        new("debrief", ["debrief me", "debrief run"], WholePhraseKind.Debrief),
        new("debrief session", ["session debrief"], WholePhraseKind.DebriefSession),
    ];

    /// <summary>
    /// The game's names a player is likely to say, given to the speech-to-text with the phrases so that it spells
    /// them as the game does (ADR 0013).
    /// </summary>
    public static IReadOnlyList<string> GameNames { get; } =
    [
        "Cutlass", "Constellation", "Freelancer", "Prospector", "Vulture", "Caterpillar",
        "Hurston", "Crusader", "ArcCorp", "microTech", "Lorville", "Orison", "Area18", "New Babbage", "Everus Harbor",
    ];

    /// <summary>
    /// The prompt for the speech-to-text: every phrase, the words of the variants no phrase has, the whole phrases and
    /// the game's names, so that a new phrase is in it (docs/voice-commands.md "Matching").
    /// </summary>
    public static string Prompt { get; } = PromptWith(GameNames);

    /// <summary>
    /// The prompt chosen by <c>voice measure-names</c> (#709): <see cref="Prompt"/> with the universe's
    /// <paramref name="places"/> and <paramref name="ships"/> after its own names, a place then a ship in turn,
    /// added while the prompt fits <paramref name="limit"/> in the model's tokens (docs/voice-commands.md "Matching").
    /// With neither, or when <see cref="Prompt"/> alone doesn't fit, it is <see cref="Prompt"/>, never cut here.
    /// </summary>
    /// <param name="tokens">The model's count of a text's tokens.</param>
    /// <param name="limit">The most tokens of a prompt the model keeps.</param>
    public static string PromptFor(IReadOnlyList<string> places, IReadOnlyList<string> ships, Func<string, int> tokens, int limit) =>
        PromptCandidate.Universe(places, ships, tokens, limit).Prompt;

    /// <summary>
    /// The prompt's phrases and the words of the variants, followed by <paramref name="names"/>, so that
    /// <c>voice measure-names</c> builds each candidate as the app's own prompt is built (docs/voice-listening.md
    /// "Measuring the Names Heard").
    /// </summary>
    public static string PromptWith(IEnumerable<string> names)
    {
        var phrases = Commands.Select(c => c.Phrase)
            .Concat(Confirmations.Select(c => c.Phrase))
            .Concat(AppPhrases.Select(c => c.Phrase))
            .ToList();
        var known = phrases.SelectMany(p => p.Split(' ')).ToHashSet(StringComparer.Ordinal);
        var extra = Commands.SelectMany(c => c.Variants)
            .SelectMany(v => v.Split(' '))
            .Where(known.Add);
        return string.Join(", ", phrases.Concat(extra).Concat(names)) + ".";
    }
}
