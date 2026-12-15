using Mags.Voice.Commands;
using Mags.Voice.Phrases;
using Mags.Voice.Speaking;

namespace Mags.Tests.Voice;

public sealed class FixedLinesTests
{
    [Fact]
    public void EachLine_HasAUniqueName_AndNoDigit()
    {
        Assert.Equal(FixedLines.All.Count, FixedLines.All.Select(c => c.Name).Distinct(StringComparer.Ordinal).Count());
        Assert.All(FixedLines.All, line => Assert.DoesNotContain(line.Words, char.IsDigit));
    }

    [Fact]
    public void EachReply_ShowsALineOfTheTable_ButACommandSentShowsNone()
    {
        Reply[] plain = [new SayAgain(), new NoFocus(), new NotBound(), new GameRefused(), new NoGame(), new OnlyFirstThree(), new Cancelled()];
        var replies = plain.Concat(PhraseTable.Commands.Where(c => c.Destructive).Select(c => (Reply)new Question(c)));

        Assert.All(replies, reply => Assert.True(reply.Line is { } line && FixedLines.Find(line) is not null, reply.Line));
        Assert.Null(((Reply)new Sent()).Line);
    }

    [Fact]
    public void TheQuestions_AskForTheConfirmation()
    {
        Assert.Equal("Eject? Say confirm.", FixedLines.Find("confirm_eject")?.Words);
        Assert.Equal("Self destruct? Say confirm.", FixedLines.Find("confirm_self_destruct")?.Words);
    }

    [Fact]
    public void Question_IsADestructiveCommandsLine()
    {
        var eject = PhraseTable.Commands.First(p => p.Destructive);

        Assert.NotNull(FixedLines.Find(FixedLines.Question(eject)));
    }

    /// <summary>
    /// No line's name is a string literal outside the table, so that a renamed line is a compile error and not a line
    /// the speaker can't find (#226).
    /// </summary>
    [Fact]
    public void LineNames_AreLiteralsOnlyInTheTable()
    {
        var names = FixedLines.All.Select(c => c.Name).ToList();
        var found = RepoFiles.SourceFiles()
            .Where(path => Path.GetFileName(path) != "FixedLines.cs")
            .SelectMany(path => names.Where(name => File.ReadAllText(path).Contains($"\"{name}\"", StringComparison.Ordinal)).Select(name => $"{Path.GetFileName(path)}: {name}"))
            .ToList();

        // CommandRunner logs a command Windows or the game refused as "refused": a word of the log, not a line. The pipe
        // names its message that closes a connection "refused": a word of the protocol, not a line.
        Assert.Equal(["AppMessage.cs: refused", "CommandRunner.cs: refused"], found.Order(StringComparer.Ordinal));
    }
}
