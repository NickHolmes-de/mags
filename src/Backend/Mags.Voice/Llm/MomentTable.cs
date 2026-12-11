namespace Mags.Voice.Llm;

/// <summary>
/// Each moment's fixed line, the only text of it that is sent, and the most sentences a remark at it may run to
/// (docs/voice-callouts.md "The Moments"), so that a moment holds no text from the game and no figure.
/// </summary>
public static class MomentTable
{
    /// <summary>A moment's line and the most sentences of its remark.</summary>
    public sealed record Row(string Line, int Sentences);

    /// <summary>Each moment's row.</summary>
    public static IReadOnlyDictionary<Moment, Row> Rows { get; } = new Dictionary<Moment, Row>
    {
        [Moment.PlaceOfLoss] = new("Moment: landed where a ship was lost before.", 2),
        [Moment.CloseCall] = new("Moment: a close call on fuel, now past.", 2),
        [Moment.FightOver] = new("Moment: a fight just ended.", 2),
        [Moment.BackInPort] = new("Moment: back in port.", 2),
        [Moment.LongQuiet] = new("Moment: a long quiet in port.", 4),
        [Moment.SessionStart] = new("Moment: the start of a session.", 2),
    };
}
