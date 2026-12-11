using Mags.Logging;
using Mags.Protocol;

namespace Mags.App;

/// <summary>
/// Answers the settings window's Notes page (docs/app-pipe.md "Mags's Notes"): lists Mags's notes on the player on
/// <see cref="UiMessage.ListNotes"/>, and erases one or all of them through the notes' file, as <c>mags notes erase</c>
/// does, answering each with the notes as they are then. The work runs off the dispatcher, one piece at a time, in the
/// order asked, since a change may wait for the file's lock. It needs no overlay. No note is logged (DATA-5). The
/// shutdown stops it (<see cref="Stop"/>).
/// </summary>
/// <param name="notes">The notes' file, the one the briefing reads.</param>
/// <param name="post">Posts to the dispatcher, unless the shutdown has begun.</param>
/// <param name="send">Sends a message to the UI, on the dispatcher.</param>
internal sealed class NotesAsks(NotesFile notes, Action<Action> post, Action<AppMessage> send, AppLog log) : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private readonly Lock _gate = new();

    // The work's tail; under the gate.
    private Task _tail = Task.CompletedTask;

    /// <summary>The work handed off the dispatcher, so that a test can wait for it.</summary>
    internal Task Working
    {
        get
        {
            lock (_gate)
            {
                return _tail;
            }
        }
    }

    /// <summary>On the dispatcher: the page asked for the notes.</summary>
    public void List() => Then(() => Send(null));

    /// <summary>
    /// On the dispatcher: the player erased the note at <paramref name="index"/>, shown as <paramref name="note"/>. One
    /// outside <see cref="NoteBounds"/> is refused and logged, with no part of it (LOCAL-16), and the notes are sent again
    /// as <see cref="NoteErasure.Changed"/>, since no note the app holds reads so, so that the page says nothing was erased.
    /// </summary>
    public void Erase(int index, string note)
    {
        if (!NoteBounds.Holds(index, note))
        {
            log.Warning("A note's erasing was refused, since its place or its text is outside the bounds");
            Then(() => Send(NoteErasure.Changed));
            return;
        }

        Then(() =>
        {
            var erasure = notes.Erase(index, note) switch
            {
                true => NoteErasure.Erased,
                false => NoteErasure.Changed,
                null => NoteErasure.NotWritten,
            };
            log.Info(erasure switch
            {
                NoteErasure.Erased => "A note was erased from the settings window",
                NoteErasure.Changed => "A note was not erased from the settings window, since the notes had changed",
                _ => "A note could not be erased from the settings window",
            });
            Send(erasure);
        });
    }

    /// <summary>On the dispatcher: the player erased every note.</summary>
    public void EraseAll() => Then(() =>
    {
        var erased = notes.EraseAll();
        log.Info(erased ? "Every note was erased from the settings window" : "The notes could not be erased from the settings window");
        Send(erased ? NoteErasure.Erased : NoteErasure.NotWritten);
    });

    /// <summary>Stops the work, as the shutdown begins: nothing more is done.</summary>
    public void Stop() => _stop.Cancel();

    public void Dispose() => _stop.Dispose();

    /// <summary>Sends the notes as the file holds them now, with what became of the erase asked for, if any.</summary>
    private void Send(NoteErasure? erasure)
    {
        var kept = notes.Read();
        post(() => send(new AppMessage.MagsNotes(kept, erasure)));
    }

    /// <summary>Runs <paramref name="work"/> off the dispatcher after what was asked before it. A failure is logged by its type.</summary>
    private void Then(Action work)
    {
        if (_stop.IsCancellationRequested)
        {
            return;
        }

        var token = _stop.Token;
        lock (_gate)
        {
            _tail = _tail.ContinueWith(
                _ =>
                {
                    try
                    {
                        if (!token.IsCancellationRequested)
                        {
                            work();
                        }
                    }
                    catch (Exception e)
                    {
                        log.Error("Mags's notes could not be listed or erased", e);
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.None,
                TaskScheduler.Default);
        }
    }
}
