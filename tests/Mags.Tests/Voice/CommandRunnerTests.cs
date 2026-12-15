using Mags.Game.Input;
using Mags.Logging;
using Mags.Voice.Commands;
using Mags.Voice.Phrases;

namespace Mags.Tests.Voice;

public sealed class CommandRunnerTests : IDisposable
{
    private readonly StringWriter _logText = new();
    private readonly AppLog _log;
    private readonly FakeGameCommands _game = new();
    private readonly TimerTime _time = new();
    private readonly List<Reply> _replies = [];
    private readonly CommandRunner _runner;

    public CommandRunnerTests()
    {
        _log = new AppLog(_logText, TimeProvider.System, profile: null);
        _runner = new CommandRunner(_game, _replies.Add, work => work(), _time, _log);
    }

    public void Dispose()
    {
        _runner.Dispose();
        _asking?.Dispose();
        _log.Dispose();
        _logText.Dispose();
    }

    // A runner that hands an unmatched utterance to a stand-in for the LLM, and the exchanges it was handed.
    private CommandRunner? _asking;
    private readonly List<CancellationToken> _exchanges = [];

    private CommandRunner Asking()
    {
        _asking = new CommandRunner(_game, _replies.Add, work => work(), _time, _log, (_, exchange) => _exchanges.Add(exchange));
        return _asking;
    }

    private static void Hear(CommandRunner runner, string text) => runner.Heard(PhraseMatcher.Match(text));

    private void Hear(string text) => Hear(_runner, text);

    // The LLM's choice, as Answers hands it on: the phrases of the actions it chose, found among the table's.
    private static List<FixedPhrase> Choice(string text) => [.. Assert.IsType<HeardCommands>(PhraseMatcher.Match(text).Value).Phrases];

    // A runner that also hands a typed question to a stand-in for the LLM, and the typed exchanges it was handed.
    private readonly List<(string Text, CancellationToken Exchange)> _typed = [];

    private CommandRunner Typing()
    {
        _asking = new CommandRunner(_game, _replies.Add, work => work(), _time, _log, (_, exchange) => _exchanges.Add(exchange), askTyped: (text, exchange) => _typed.Add((text, exchange)));
        return _asking;
    }

    [Fact]
    public void Typed_AQuestion_EndsTheExchangeInFlightAndStartsItsOwn()
    {
        var runner = Typing();
        Hear(runner, "Put the wheels down.");

        runner.Typed("what did mining make");

        Assert.True(Assert.Single(_exchanges).IsCancellationRequested);
        var (text, exchange) = Assert.Single(_typed);
        Assert.Equal("what did mining make", text);
        Assert.False(exchange.IsCancellationRequested);
    }

    [Fact]
    public void Typed_TheNextQuestionOrAPress_EndsTheTypedExchange()
    {
        var runner = Typing();
        runner.Typed("first");

        runner.Typed("second");
        Assert.True(_typed[0].Exchange.IsCancellationRequested);

        runner.Pressed();
        Assert.True(_typed[1].Exchange.IsCancellationRequested);
    }

    [Fact]
    public void MomentExchange_EndsAtAPressAnUtteranceATypedQuestionTheNextMomentOrTheShutdown()
    {
        var runner = Typing();

        var pressed = runner.MomentExchange();
        runner.Pressed();
        var heard = runner.MomentExchange();
        Hear(runner, "Put the wheels down.");
        var typed = runner.MomentExchange();
        runner.Typed("what did mining make");
        var replaced = runner.MomentExchange();
        var last = runner.MomentExchange();
        runner.Dispose();

        Assert.All([pressed, heard, typed, replaced, last], token => Assert.True(token.IsCancellationRequested));
        Assert.True(runner.MomentExchange().IsCancellationRequested);
    }

    [Fact]
    public void MomentExchange_IsNoExchangeInFlight_SoACancelAfterItsPressIsNotUnderstood()
    {
        var runner = Asking();
        var moment = runner.MomentExchange();

        runner.Pressed();
        Hear(runner, "cancel");

        Assert.True(moment.IsCancellationRequested);
        Assert.Equal([typeof(SayAgain)], Kinds());
    }

    [Fact]
    public void Typed_ConfirmOrACommand_IsMatchedAgainstNoPhraseAndConfirmsNothing()
    {
        var runner = Typing();
        var destructive = PhraseTable.Commands.First(c => c.Destructive);
        runner.Heard(new HeardCommands([destructive]));
        _replies.Clear();

        runner.Typed("confirm");
        runner.Typed("deploy landing gear");

        Assert.Empty(_game.Sent);
        Assert.Empty(_replies);
        Assert.Equal(["confirm", "deploy landing gear"], _typed.Select(t => t.Text));
    }

    [Fact]
    public void Typed_AfterTheShutdown_StartsNoExchange()
    {
        var runner = Typing();
        runner.Dispose();

        runner.Typed("what did I make");

        Assert.Empty(_typed);
    }

    [Fact]
    public void Heard_TwoCommandsOneRefused_TellsOfTheOneSentOnly()
    {
        var (first, second) = (PhraseTable.Commands.First(c => !c.Destructive), PhraseTable.Commands.Last(c => !c.Destructive));
        _game.Outcomes[second.Name] = SendOutcome.NoFocus;
        var told = new List<FixedPhrase>();
        using var runner = new CommandRunner(_game, _replies.Add, work => work(), _time, _log, commandSent: told.Add);

        runner.Heard(new HeardCommands([first, second]));

        Assert.Equal([first], told);
    }

    [Fact]
    public void Chosen_WhileTheExchangeIsInFlight_IsCarriedOut()
    {
        var runner = Asking();
        Hear(runner, "Put the wheels down.");

        runner.Chosen(Choice("Deploy landing gear."), Assert.Single(_exchanges));

        Assert.Equal(["deploy_landing_gear"], _game.Sent);
    }

    [Fact]
    public void Chosen_AfterAPress_IsDropped()
    {
        var runner = Asking();
        Hear(runner, "Put the wheels down.");

        runner.Pressed();
        runner.Chosen(Choice("Deploy landing gear."), _exchanges[0]);

        Assert.True(_exchanges[0].IsCancellationRequested);
        Assert.Empty(_game.Asked);
        Assert.Contains("The actions the LLM chose were dropped, since the player had moved on", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Chosen_AfterACommand_IsDroppedAndTheConfirmationAnswersTheCommandItConfirms()
    {
        // #206: the LLM's self-destruct arrives after the player said "eject"; "confirm" sends eject, and only eject.
        var runner = Asking();
        Hear(runner, "Put the wheels down.");
        Hear(runner, "Eject.");

        runner.Chosen(Choice("Self destruct."), _exchanges[0]);
        Hear(runner, "Confirm.");

        Assert.Equal(["eject"], _game.Sent);
        Assert.Equal([typeof(Question), typeof(Sent)], Kinds());
        Assert.Equal(["confirm_eject"], _replies.Where(r => r.Value is Question).Select(r => r.Line));
    }

    [Fact]
    public void Chosen_AfterCancel_IsDroppedAndTheCancelIsAnswered()
    {
        var runner = Asking();
        Hear(runner, "Put the wheels down.");
        runner.Pressed();
        Hear(runner, "Cancel.");

        runner.Chosen(Choice("Deploy landing gear."), _exchanges[0]);

        Assert.Empty(_game.Asked);
        Assert.Equal([typeof(Cancelled)], Kinds());
    }

    [Fact]
    public void Cancel_AfterTheExchangeEndedOfItself_IsNoCommand()
    {
        var runner = Asking();
        Hear(runner, "Put the wheels down.");
        runner.ExchangeDone(_exchanges[0]);

        Hear(runner, "Cancel.");

        // Its token is cancelled all the same, so that its answer still queued is not spoken, but nothing was in flight.
        Assert.True(_exchanges[0].IsCancellationRequested);
        Assert.Equal([typeof(SayAgain)], Kinds());
        Assert.DoesNotContain("The exchange in flight was ended", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Cancel_InAPressThatCutTheAnswerOfAnExchangeEndedOfItself_IsCancelled()
    {
        // #321: a round-2 answer is queued whole as its exchange ends; the press cuts it, and "cancel" answers as one.
        var runner = Asking();
        Hear(runner, "Put the wheels down.");
        runner.ExchangeDone(_exchanges[0]);

        runner.Pressed(answerCut: true);
        Hear(runner, "Cancel.");

        Assert.True(_exchanges[0].IsCancellationRequested);
        Assert.Equal([typeof(Cancelled)], Kinds());
    }

    [Fact]
    public void APress_AfterTheExchangeEndedOfItself_EndsItsAnswer()
    {
        var runner = Asking();
        Hear(runner, "Put the wheels down.");
        runner.ExchangeDone(_exchanges[0]);
        Assert.False(_exchanges[0].IsCancellationRequested);

        runner.Pressed();

        Assert.True(_exchanges[0].IsCancellationRequested);
    }

    [Fact]
    public void TheExchangeStillAnswering_IsNotEndedWithoutAPress()
    {
        var runner = Asking();
        Hear(runner, "Put the wheels down.");

        runner.ExchangeDone(_exchanges[0]);

        Assert.False(_exchanges[0].IsCancellationRequested);
    }

    [Fact]
    public void Chosen_AfterTheShutdown_IsDroppedWithTheConfirmationWaiting()
    {
        var runner = Asking();
        Hear(runner, "Eject.");
        Hear(runner, "Put the wheels down.");

        runner.Dispose();
        runner.Chosen(Choice("Self destruct."), _exchanges[0]);
        Hear(runner, "Confirm.");

        Assert.True(_exchanges[0].IsCancellationRequested);
        Assert.Empty(_game.Asked);
        Assert.Equal(0, _time.Pending);
    }

    [Fact]
    public void Heard_AfterTheShutdown_IsNotCarriedOut()
    {
        _runner.Dispose();

        Hear("Deploy landing gear.");

        Assert.Empty(_game.Asked);
        Assert.Empty(_replies);
        Assert.Contains("An utterance recognised as the app exits was dropped", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Heard_ACommandAfterTheExchange_IsSentAndTheExchangeEnds()
    {
        var runner = Asking();
        Hear(runner, "Put the wheels down.");

        Hear(runner, "Lights on.");

        Assert.True(_exchanges[0].IsCancellationRequested);
        Assert.Equal(["lights_on"], _game.Sent);
    }

    [Fact]
    public void Heard_ACommand_IsSentOnce_AndRepliedToAsSent()
    {
        Hear("Deploy landing gear.");

        Assert.Equal(["deploy_landing_gear"], _game.Sent);
        Assert.Equal([typeof(Sent)], Kinds());
        Assert.Contains("The command deploy_landing_gear was sent", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Heard_ACommandWithoutTheFocus_IsNotSentAndSaysWhy()
    {
        _game.Outcomes["toggle_lights"] = SendOutcome.NoFocus;

        Hear("Toggle lights.");

        Assert.Empty(_game.Sent);
        Assert.Equal([typeof(NoFocus)], Kinds());
        Assert.Equal("no_focus", _replies[0].Line);
        Assert.Contains("The command toggle_lights was not sent: the game lacked the focus", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Heard_SeveralWithOneNotSent_SendsTheRestAndSaysTheFirstReason()
    {
        _game.Outcomes["deploy_landing_gear"] = SendOutcome.NotBound;
        _game.Outcomes["lights_on"] = SendOutcome.Refused;

        Hear("Gear down, lights on and then enable VTOL.");

        Assert.Equal(["enable_vtol"], _game.Sent);
        Assert.Equal(["deploy_landing_gear", "lights_on", "enable_vtol"], _game.Asked);
        Assert.Equal([typeof(NotBound)], Kinds());
    }

    [Fact]
    public void Heard_MoreThanThree_SendsTheFirstThreeAndSaysSo()
    {
        Hear("Gear down, lights on, open the doors and launch decoys.");

        Assert.Equal(["deploy_landing_gear", "lights_on", "open_the_doors"], _game.Sent);
        Assert.Equal([typeof(Sent), typeof(OnlyFirstThree)], Kinds());
        Assert.Contains("Only the first 3 of 4 commands are carried out", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Heard_NoGame_SendsNothing()
    {
        _game.GameRunning = false;

        Hear("Eject.");

        Assert.Empty(_game.Asked);
        Assert.Equal([typeof(NoGame)], Kinds());
    }

    [Fact]
    public void Heard_ADestructiveCommandConfirmed_IsSentOnlyThen()
    {
        Hear("Eject.");

        Assert.Empty(_game.Asked);
        var question = Assert.Single(_replies);
        Assert.IsType<Question>(question.Value);
        Assert.Equal("confirm_eject", question.Line);
        Assert.Equal(CommandRunner.QuestionWait + CommandRunner.ConfirmationTimeout, _time.LastDue);

        Hear("Confirm.");

        Assert.Equal(["eject"], _game.Sent);
        Assert.Equal([typeof(Question), typeof(Sent)], Kinds());
        Assert.Equal(0, _time.Pending);

        // A second confirmation is no command, so that one never carries over.
        Hear("Confirm.");
        Assert.Equal(["eject"], _game.Sent);
        Assert.Equal(typeof(SayAgain), _replies[^1].Value?.GetType());
    }

    [Fact]
    public void Heard_ADestructiveCommandNotConfirmedInTime_IsDropped()
    {
        Hear("Self destruct.");

        _time.FireAll();
        Hear("Confirm.");

        Assert.Empty(_game.Asked);
        Assert.Equal([typeof(Question), typeof(Cancelled), typeof(SayAgain)], Kinds());
        Assert.Contains("The confirmation of self_destruct timed out", _logText.ToString(), StringComparison.Ordinal);
    }

    // The question's line, done with as the speaker tells it: began is whether it began to be shown.
    private void QuestionEnded(bool began) => ((Question)_replies.Last(r => r.Value is Question).Value!).Ended!(began);

    [Fact]
    public void TheTimeOut_RunsFromTheEndOfTheQuestionsLine()
    {
        Hear("Eject.");

        // The line waits in the queue and is shown: 25 s pass before it ends, longer than the time-out itself.
        _time.Advance(TimeSpan.FromSeconds(25));
        QuestionEnded(began: true);

        Assert.Equal(CommandRunner.ConfirmationTimeout, _time.LastDue);
        Assert.Equal(1, _time.Pending);
        _time.FireAll();
        Assert.Equal([typeof(Question), typeof(Cancelled)], Kinds());
        Assert.Contains("The confirmation of eject timed out", _logText.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void TheTimeOut_BehindAnotherLine_IsNotShortened()
    {
        Hear("Eject.");

        // A long answer is shown first, past the 10 s the question would be given, and the question has not been shown.
        _time.Advance(TimeSpan.FromSeconds(12));
        Assert.True(_time.LastDue > TimeSpan.FromSeconds(12));
        Assert.Equal([typeof(Question)], Kinds());

        QuestionEnded(began: true);
        Hear("Confirm.");

        Assert.Equal(["eject"], _game.Sent);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(4, 6)]
    [InlineData(12, 0)]
    public void TheTimeOut_WithTheLineNotShown_RunsFromTheQuestion(int secondsLater, int secondsLeft)
    {
        Hear("Eject.");

        _time.Advance(TimeSpan.FromSeconds(secondsLater));
        QuestionEnded(began: false);

        Assert.Equal(TimeSpan.FromSeconds(secondsLeft), _time.LastDue);
        Assert.Equal(1, _time.Pending);
    }

    [Fact]
    public void TheQuestionsEnd_AfterTheConfirmation_SetsNoTimeOut()
    {
        Hear("Eject.");
        Hear("Confirm.");

        QuestionEnded(began: true);

        Assert.Equal(0, _time.Pending);
    }

    [Fact]
    public void AnEarlierQuestionsEnd_DoesNotTimeTheLaterOne()
    {
        Hear("Eject.");
        var first = (Question)_replies[0].Value!;
        Hear("Self destruct.");

        first.Ended!(true);

        Assert.Equal(CommandRunner.QuestionWait + CommandRunner.ConfirmationTimeout, _time.LastDue);
    }

    [Fact]
    public void Heard_AnotherUtteranceWhileOneWaits_DropsItAndIsHandledAsItself()
    {
        Hear("Eject.");

        Hear("Launch decoys.");
        Hear("Confirm.");

        Assert.Equal(["launch_decoys"], _game.Sent);
        Assert.Equal([typeof(Question), typeof(Cancelled), typeof(Sent), typeof(SayAgain)], Kinds());
    }

    [Fact]
    public void Heard_Cancel_DropsTheCommandWaiting()
    {
        Hear("Eject.");

        Hear("Cancel.");

        Assert.Empty(_game.Asked);
        Assert.Equal([typeof(Question), typeof(Cancelled)], Kinds());
        Assert.Equal(0, _time.Pending);
    }

    [Fact]
    public void Heard_ADestructiveCommandAmongOthers_SendsThemAndWaitsForTheConfirmation()
    {
        Hear("Lights off and eject.");

        Assert.Equal(["lights_off"], _game.Sent);
        Assert.Equal([typeof(Question), typeof(Sent)], Kinds());
    }

    [Fact]
    public void Heard_ASecondDestructiveCommand_ReplacesTheFirst()
    {
        Hear("Eject.");
        Hear("Self destruct.");

        Hear("Confirmed.");

        Assert.Equal(["self_destruct"], _game.Sent);
    }

    [Fact]
    public void Heard_Unmatched_IsNotUnderstoodAndSendsNothing()
    {
        Hear("Put the wheels down.");

        Assert.Empty(_game.Asked);
        Assert.Equal([typeof(SayAgain)], Kinds());
    }

    [Fact]
    public void Heard_NoSpeech_SaysNothing()
    {
        Hear("[BLANK_AUDIO]");

        Assert.Empty(_replies);
    }

    private List<Type> Kinds() => [.. _replies.Select(r => r.Value!.GetType())];

    private sealed class FakeGameCommands : IGameCommands
    {
        public bool GameRunning { get; set; } = true;

        /// <summary>The outcome of each command by its name; sent when none is given.</summary>
        public Dictionary<string, SendOutcome> Outcomes { get; } = [];

        public List<string> Asked { get; } = [];

        public List<string> Sent { get; } = [];

        public void Send(FixedPhrase command, Action<SendOutcome> done)
        {
            Asked.Add(command.Name);
            var outcome = Outcomes.GetValueOrDefault(command.Name, SendOutcome.Sent);
            if (outcome == SendOutcome.Sent)
            {
                Sent.Add(command.Name);
            }

            done(outcome);
        }
    }
}
