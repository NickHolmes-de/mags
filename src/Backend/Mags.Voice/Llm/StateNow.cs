namespace Mags.Voice.Llm;

/// <summary>
/// The state now, as one read gives it as an exchange starts: the state note's items, the situation, null with no
/// stream or no game running, and what has happened this session, null outside a session or when it can't be read.
/// </summary>
public sealed record StateNow(IReadOnlyList<StateNoteItem> Items, Situation? Situation = null, SessionEvents? Session = null)
{
    /// <summary>Nothing out of its band, no situation and no session.</summary>
    public static StateNow None { get; } = new([]);
}
