namespace Mags.Voice.Llm;

/// <summary>
/// Each moment's fixed line and the most sentences a remark at it may run to (docs/voice-callouts.md "The Moments"),
/// from which the only text of it that is sent is built, so that a moment holds no text from the game and no figure.
/// </summary>
public static class MomentTable
{
    /// <summary>A moment's line and the most sentences of its remark, from two to five.</summary>
    public sealed record Row(string Line, int Sentences)
    {
        /// <summary>
        /// The text of the moment that is sent and the transcript's words: the line, then the length asked, a sentence
        /// under <see cref="Sentences"/>, and how to say nothing, last in the first message, so that the length is the
        /// last thing the model reads (docs/voice-callouts.md "The Exchange", #728). The length is a word, never a digit.
        /// </summary>
        public string Sent => $"{Line} {Asked(Sentences - 1)}, or {Moments.Quiet}.";

        private static string Asked(int sentences) => sentences switch
        {
            1 => "One sentence and never a second",
            2 => "Up to two sentences, never more",
            3 => "Up to three sentences, never more",
            4 => "Up to four sentences, never more",
            _ => throw new ArgumentOutOfRangeException(nameof(sentences)),
        };
    }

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
