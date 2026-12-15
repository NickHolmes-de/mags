using System.Globalization;
using Mags.Game.Input;
using Mags.Logging;
using Mags.Voice.Phrases;

namespace Mags.Voice.Commands;

/// <summary>
/// Carries out what an utterance said (docs/voice-commands.md "Carrying Out a Command", "Destructive Actions"): each
/// command as one press of its action, in the order spoken, at most three of them (GAME-15, GAME-17); a destructive one
/// only once "confirm", spoken alone in a new utterance, has confirmed it within the time-out (GAME-11). Nothing is
/// sent but the commands of an utterance, and nothing is sent again without a new one. What the player hears goes to
/// <c>reply</c>, and the log names each command by its name, never the words.
/// </summary>
/// <remarks>
/// Runs on the dispatcher only, as do the queue's results; the time-out is posted to it. It ends the LLM's exchange in
/// flight once the player has moved on (docs/voice-llm.md "One Exchange"): at a press, at any utterance and at
/// <see cref="Dispose"/>. The actions an exchange chose are carried out only while it has not ended (GAME-11, GAME-15).
/// </remarks>
/// <param name="post">Runs work on the dispatcher: <c>Dispatcher.Post</c>.</param>
/// <param name="ask">
/// Hands an utterance no fixed phrase matched to the LLM (docs/voice-llm.md "When It Is Called"), with the token that
/// ends its exchange; with none, it is not understood.
/// </param>
/// <param name="ownPhrase">
/// Carries out one of the app's own phrases (docs/voice-callouts.md "The App's Own Phrases"); with none, it does
/// nothing.
/// </param>
/// <param name="commandSent">Told of each command the game took, on the dispatcher, so that the overlay shows it.</param>
/// <param name="askTyped">
/// Hands a typed question to the LLM as an exchange without actions (docs/overlay.md "Typed Questions"), with the token
/// that ends its exchange; with none, a typed question is dropped.
/// </param>
public sealed class CommandRunner(IGameCommands game, Action<Reply> reply, Action<Action> post, TimeProvider time, AppLog log, Action<Unmatched, CancellationToken>? ask = null, Action<WholePhraseKind>? ownPhrase = null, Action<FixedPhrase>? commandSent = null, Action<string, CancellationToken>? askTyped = null) : IDisposable
{
    /// <summary>How long a destructive command waits for its confirmation, from the end of its question's line.</summary>
    public static readonly TimeSpan ConfirmationTimeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// How long the question's line may take to be done with, waiting in the speaker's queue and shown, before the
    /// time-out runs out regardless, so that a confirmation is never open without end when the speaker never answers.
    /// </summary>
    public static readonly TimeSpan QuestionWait = TimeSpan.FromSeconds(30);

    /// <summary>The most commands one utterance carries out (GAME-17).</summary>
    public const int MostCommands = 3;

    // The destructive command waiting for its confirmation, its time-out, a count that tells a stale time-out from
    // the current one, and the timestamp of its question.
    private FixedPhrase? _waiting;
    private ITimer? _timeout;
    private int _asked;
    private long _askedAt;

    // The LLM's exchange in flight, cancelled once the player moves on; null when none is.
    private CancellationTokenSource? _exchange;

    // The last exchange that ended of itself, whose answer may still be queued to the speaker: cancelled once the player
    // moves on, as one in flight is, so that the speaker drops what is left of it; null when none is.
    private CancellationTokenSource? _answering;

    // A moment's exchange, ended as the player's is, but never counted as one in flight, since nobody asked; null for none.
    private CancellationTokenSource? _moment;

    // Whether the last press ended an exchange, so that a "cancel" spoken in it is answered as one.
    private bool _pressEnded;

    // Whether the app is exiting, after which nothing is carried out.
    private bool _disposed;

    /// <summary>
    /// Push-to-talk starts again with new buttons: the player has moved on without a press, so the exchange in flight
    /// ends and a command waiting is dropped without a word, so that a "confirm" in the new buttons' first press can't
    /// send a command asked for before.
    /// </summary>
    public void ButtonsChanged()
    {
        EndExchange();
        _pressEnded = false;
        if (_waiting is { } command)
        {
            Clear();
            log.Info($"The confirmation of {command.Name} was dropped, since the push-to-talk buttons changed");
        }
    }

    /// <summary>
    /// A push-to-talk button was pressed: the player is moving on, so the exchange in flight ends.
    /// <paramref name="answerCut"/> says that the press cut an answer still to be spoken (<c>Speaker.Hold</c>), so that
    /// the press counts as ending its exchange even when that exchange had ended of itself.
    /// </summary>
    public void Pressed(bool answerCut = false) => _pressEnded = EndExchange() | answerCut;

    /// <summary>
    /// The actions an exchange chose, on the dispatcher: carried out as a matched utterance's commands are, unless the
    /// exchange ended before they arrived, as it does once the player has moved on.
    /// </summary>
    public void Chosen(IReadOnlyList<FixedPhrase> commands, CancellationToken exchange)
    {
        ArgumentNullException.ThrowIfNull(commands);
        if (exchange.IsCancellationRequested || _disposed)
        {
            log.Info("The actions the LLM chose were dropped, since the player had moved on");
            return;
        }

        Drop();
        Carry(commands);
    }

    /// <summary>
    /// The exchange given ended of itself, answered or not, so that "cancel" no longer counts it as in flight. Its token
    /// is kept until the player moves on, and then cancelled, so that its answer still queued is not spoken.
    /// </summary>
    public void ExchangeDone(CancellationToken exchange)
    {
        if (_exchange is { } current && current.Token == exchange)
        {
            _exchange = null;
            _answering?.Dispose();
            _answering = current;
        }
    }

    /// <summary>Handles one utterance, on the dispatcher; one heard once the app is exiting is dropped.</summary>
    public void Heard(Utterance utterance)
    {
        if (_disposed)
        {
            log.Info("An utterance recognised as the app exits was dropped");
            return;
        }

        // Any utterance ends the exchange in flight, as its press did, so that nothing an earlier one asked for is sent
        // after it.
        var ended = EndExchange() | _pressEnded;
        _pressEnded = false;
        switch (utterance)
        {
            case NoSpeech:
                return;
            case HeardWholePhrase { Phrase.Kind: WholePhraseKind.Confirm }:
                Confirm();
                return;
            case HeardWholePhrase { Phrase.Kind: WholePhraseKind.Cancel }:
                // "Cancel" with an exchange ended and nothing waiting is answered as a cancel, since it was one.
                if (!Drop())
                {
                    Say(ended ? new Cancelled() : new SayAgain());
                }

                return;
            case HeardWholePhrase whole:
                // The app's own phrases drop a command waiting, as any utterance does, and send nothing to the game.
                Drop();
                if (ownPhrase is null)
                {
                    log.Info($"The phrase {whole.Phrase.Name} does nothing here");
                }
                else
                {
                    log.Info($"The phrase {whole.Phrase.Name} was heard");
                    ownPhrase(whole.Phrase.Kind);
                }

                return;
            case Unmatched unmatched:
                Drop();
                if (ask is null)
                {
                    Say(new SayAgain());
                }
                else
                {
                    _exchange = new CancellationTokenSource();
                    ask(unmatched, _exchange.Token);
                }

                return;
            case HeardCommands commands:
                Drop();
                Carry(commands.Phrases);
                return;
        }
    }

    /// <summary>
    /// A question the player typed, on the dispatcher (docs/overlay.md "Typed Questions"): it ends the exchange in
    /// flight, as an utterance does, and starts its own, which a press, an utterance, the next typed question and the
    /// shutdown end in turn. Its text is matched against nothing, no fixed phrase, own phrase or confirmation, and a
    /// command waiting is left as it is, so that it can neither send an action nor confirm or cancel one (LOCAL-17).
    /// One typed once the app is exiting is dropped.
    /// </summary>
    public void Typed(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (_disposed || askTyped is null)
        {
            return;
        }

        EndExchange();
        _pressEnded = false;
        _exchange = new CancellationTokenSource();
        askTyped(text, _exchange.Token);
    }

    /// <summary>
    /// The token of a moment's exchange (docs/voice-callouts.md "When He Never Speaks"), on the dispatcher: it ends as a
    /// player's does, at a press, any utterance, a typed question or the shutdown, so that a remark is dropped once the
    /// player has moved on, but it is never the exchange in flight, so that "cancel" never counts it. A new one ends the
    /// last; one asked for once the app is exiting is ended already.
    /// </summary>
    public CancellationToken MomentExchange()
    {
        EndMoment();
        if (_disposed)
        {
            return new CancellationToken(canceled: true);
        }

        _moment = new CancellationTokenSource();
        return _moment.Token;
    }

    /// <summary>At shutdown: the exchange in flight ends, and nothing waits any longer.</summary>
    public void Dispose()
    {
        _disposed = true;
        EndExchange();
        Clear();
    }

    /// <summary>
    /// Ends the exchange in flight, if one is, and silences what the last one to end of itself left queued; false when
    /// none was in flight.
    /// </summary>
    private bool EndExchange()
    {
        EndMoment();
        if (_answering is { } answering)
        {
            // Cancelled, then disposed: the token stays cancelled for the sayings that carry it.
            _answering = null;
            answering.Cancel();
            answering.Dispose();
        }

        if (_exchange is not { } exchange)
        {
            return false;
        }

        // Cancelled but not disposed, since the exchange may still be registering with its token; it holds no timer.
        _exchange = null;
        exchange.Cancel();
        log.Info("The exchange in flight was ended, since the player moved on");
        return true;
    }

    /// <summary>Ends a moment's exchange, if one is; cancelled but not disposed, as the player's is, since the moment may still be registering with its token.</summary>
    private void EndMoment()
    {
        if (_moment is { } moment)
        {
            _moment = null;
            moment.Cancel();
        }
    }

    /// <summary>
    /// Carries out the first three commands, in order: a destructive one waits for its confirmation, and the rest are
    /// sent. Once every send has answered, the player is shown the first reason one was not sent, and nothing when all
    /// were.
    /// </summary>
    private void Carry(IReadOnlyList<FixedPhrase> commands)
    {
        if (!game.GameRunning)
        {
            log.Info("No command was carried out, since the game isn't running");
            Say(new NoGame());
            return;
        }

        var carried = commands.Take(MostCommands).ToList();
        var tooMany = commands.Count > MostCommands;
        if (tooMany)
        {
            log.Info(string.Create(CultureInfo.InvariantCulture, $"Only the first {MostCommands} of {commands.Count} commands are carried out"));
        }

        var sent = carried.Where(c => !c.Destructive).ToList();
        foreach (var destructive in carried.Where(c => c.Destructive))
        {
            Ask(destructive);
        }

        Send(sent, tooMany);
    }

    /// <summary>Sends the commands, each its own (GAME-15), and replies once all have answered.</summary>
    private void Send(List<FixedPhrase> commands, bool tooMany)
    {
        if (commands.Count == 0)
        {
            if (tooMany)
            {
                Say(new OnlyFirstThree());
            }

            return;
        }

        var outcomes = new SendOutcome?[commands.Count];
        var answered = 0;
        for (var i = 0; i < commands.Count; i++)
        {
            var index = i;
            var command = commands[i];
            game.Send(command, outcome =>
            {
                outcomes[index] = outcome;
                log.Info(outcome == SendOutcome.Sent
                    ? $"The command {command.Name} was sent"
                    : $"The command {command.Name} was not sent: {Describe(outcome)}");
                if (outcome == SendOutcome.Sent)
                {
                    commandSent?.Invoke(command);
                }

                if (++answered < commands.Count)
                {
                    return;
                }

                // The first reason in the order spoken, so that the player hears why the earliest one failed.
                var failed = outcomes.FirstOrDefault(o => o != SendOutcome.Sent);
                Say(failed is { } reason ? ReplyFor(reason) : new Sent());
                if (tooMany)
                {
                    Say(new OnlyFirstThree());
                }
            });
        }
    }

    /// <summary>
    /// Asks for the confirmation of a destructive command, replacing one already waiting. Its time-out is set once the
    /// question's line is done with (<see cref="QuestionEnded"/>); until then only <see cref="QuestionWait"/> bounds it.
    /// </summary>
    private void Ask(FixedPhrase command)
    {
        _waiting = command;
        var asked = ++_asked;
        _askedAt = time.GetTimestamp();
        TimeOutIn(asked, QuestionWait + ConfirmationTimeout);
        log.Info($"A confirmation of {command.Name} was asked");
        Say(new Question(command, began => post(() => QuestionEnded(asked, began))));
    }

    /// <summary>
    /// The question's line is done with: the time-out runs from now when it began to be shown, whether its reading
    /// time ran out or a press cut it off, so that a line that waited in the queue doesn't shorten the player's time,
    /// and from the question when the line was dropped or the speaker was off.
    /// </summary>
    private void QuestionEnded(int asked, bool began)
    {
        if (asked != _asked || _waiting is null)
        {
            return;
        }

        var left = began ? ConfirmationTimeout : ConfirmationTimeout - time.GetElapsedTime(_askedAt);
        TimeOutIn(asked, left > TimeSpan.Zero ? left : TimeSpan.Zero);
    }

    private void TimeOutIn(int asked, TimeSpan due)
    {
        _timeout?.Dispose();
        _timeout = time.CreateTimer(_ => post(() => TimedOut(asked)), null, due, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Sends the command waiting, as any other is sent; with nothing waiting, "confirm" is no command.</summary>
    private void Confirm()
    {
        if (_waiting is not { } command)
        {
            log.Info("A confirmation came with nothing waiting");
            Say(new SayAgain());
            return;
        }

        Clear();
        log.Info($"The confirmation of {command.Name} was given");
        if (!game.GameRunning)
        {
            log.Info("No command was carried out, since the game isn't running");
            Say(new NoGame());
            return;
        }

        Send([command], tooMany: false);
    }

    private void TimedOut(int asked)
    {
        if (asked != _asked || _waiting is not { } command)
        {
            return;
        }

        Clear();
        log.Info($"The confirmation of {command.Name} timed out");
        Say(new Cancelled());
    }

    /// <summary>Drops the command waiting, if one is, and says so; false when none was.</summary>
    private bool Drop()
    {
        if (_waiting is not { } command)
        {
            return false;
        }

        Clear();
        log.Info($"The confirmation of {command.Name} was cancelled");
        Say(new Cancelled());
        return true;
    }

    private void Clear()
    {
        _waiting = null;
        _timeout?.Dispose();
        _timeout = null;
    }

    private void Say(Reply what) => reply(what);

    private static Reply ReplyFor(SendOutcome outcome) => outcome switch
    {
        SendOutcome.NoFocus => new NoFocus(),
        SendOutcome.NotBound => new NotBound(),
        _ => new GameRefused(),
    };

    private static string Describe(SendOutcome outcome) => outcome switch
    {
        SendOutcome.NoFocus => "the game lacked the focus",
        SendOutcome.NotBound => "its action has no keyboard binding",
        SendOutcome.NoScanCode => "its key can't be sent",
        SendOutcome.NotInTable => "its action is not in the table",
        _ => "refused",
    };
}
