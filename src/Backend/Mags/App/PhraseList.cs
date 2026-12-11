using Mags.Game.Bindings;
using Mags.Protocol;
using Mags.Reports;
using Mags.Voice.Phrases;

namespace Mags.App;

/// <summary>
/// The fixed phrases whose action has no keyboard binding (docs/voice-commands.md "The First List"), worked out once
/// for <c>voice check</c> and the Phrases page, and sent to the page when it asks and again when the
/// bindings change. Every member but <see cref="Unbound"/> is called on the dispatcher.
/// </summary>
/// <param name="phrases">The fixed phrases: <see cref="PhraseTable.Commands"/>.</param>
/// <param name="bindings">
/// The bindings now, and whether they are the player's: theirs while the game runs, and the defaults while it does not.
/// </param>
/// <param name="send">Sends a message to the connected window, if one is.</param>
internal sealed class PhraseList(
    IReadOnlyList<FixedPhrase> phrases,
    Func<(ActionBindings Bindings, bool Players)> bindings,
    Action<AppMessage> send)
{
    // The bindings the list last sent was worked out from, by reference, since the store keeps one merge until the
    // file changes; null when none was sent to the window connected, which then has not asked.
    private (ActionBindings Bindings, bool Players)? _sent;

    /// <summary>
    /// Each of <paramref name="phrases"/> whose action has no keyboard binding in <paramref name="bindings"/>, in their
    /// order, with where the game's key-bindings screen shows the action, cleaned (GAME-13), since the table's names
    /// come from the game's files.
    /// </summary>
    public static IReadOnlyList<UnboundPhrase> Unbound(IReadOnlyList<FixedPhrase> phrases, ActionBindings bindings) =>
        [.. Keys(phrases, bindings)
            .Where(key => !key.Bound)
            .Select(key => new UnboundPhrase(key.Phrase.Phrase, key.Phrase.Variants, key.Category, key.ActionName, key.Phrase.ActionMap, key.Phrase.Action))];

    /// <summary>
    /// Each of <paramref name="phrases"/>, in their order, with where the game's key-bindings screen shows its action,
    /// cleaned (GAME-13), and whether the action has a keyboard binding in <paramref name="bindings"/>: the list
    /// <see cref="Unbound"/> takes the unbound from, and the crew member's store's <c>commands</c> (docs/crew-member-query.md "The Views").
    /// </summary>
    public static IReadOnlyList<PhraseKey> Keys(IReadOnlyList<FixedPhrase> phrases, ActionBindings bindings)
    {
        ArgumentNullException.ThrowIfNull(phrases);
        ArgumentNullException.ThrowIfNull(bindings);
        var keys = new List<PhraseKey>(phrases.Count);
        foreach (var phrase in phrases)
        {
            var bound = bindings.Find(phrase.ActionMap, phrase.Action);

            // Some of the game's names hold a written line break ("Headlights\n(Enable)"), which the screen shows as one.
            // An empty category or name is shown as the action's map or name, so that no place is left blank.
            keys.Add(new PhraseKey(
                phrase,
                bound is null ? null : ConsoleText.Clean(bound.Action.Category is { Length: > 0 } category ? category : phrase.ActionMap),
                bound is null ? null : ConsoleText.Clean(bound.Action.DisplayName is { Length: > 0 } shown ? shown.Replace("\\n", " ", StringComparison.Ordinal) : phrase.Action),
                bound is { Binding: not null }));
        }

        return keys;
    }

    /// <summary>
    /// Every phrase with whether its action has a key, from the bindings now, and whether they are the player's, for the
    /// store's <c>commands</c>. Called on the dispatcher.
    /// </summary>
    public CommandKeys Now()
    {
        var (now, players) = bindings();
        return new CommandKeys(Keys(phrases, now), players);
    }

    /// <summary>A window connected: it is sent the list once it asks.</summary>
    public void Connected() => _sent = null;

    /// <summary>The page asked: it is sent the list, whatever was sent before.</summary>
    public void Asked() => Send(bindings());

    /// <summary>
    /// The bindings may have changed, as the game started or ended: a window that has asked is sent the list again
    /// when it was worked out from other bindings.
    /// </summary>
    public void BindingsMayHaveChanged()
    {
        if (_sent is not { } sent)
        {
            return;
        }

        var now = bindings();
        if (!ReferenceEquals(now.Bindings, sent.Bindings) || now.Players != sent.Players)
        {
            Send(now);
        }
    }

    private void Send((ActionBindings Bindings, bool Players) now)
    {
        _sent = now;
        send(new AppMessage.Phrases(now.Players, phrases.Count, Unbound(phrases, now.Bindings)));
    }
}

/// <summary>A fixed phrase, where the key-bindings screen shows its action (null for an action not in the table), and whether the action has a keyboard binding.</summary>
internal sealed record PhraseKey(FixedPhrase Phrase, string? Category, string? ActionName, bool Bound);

/// <summary>Every fixed phrase's <see cref="PhraseKey"/>, and whether they were worked out from the player's bindings or the defaults.</summary>
internal sealed record CommandKeys(IReadOnlyList<PhraseKey> Keys, bool Players);
