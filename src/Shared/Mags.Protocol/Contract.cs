namespace Mags.Protocol;

/// <summary>
/// The names and the protocol's version the background app and the UI executable share, so that each is written once:
/// the protocol's version (docs/app-pipe.md "The Handshake"), the pipe's name (docs/app-pipe.md "The Pipe"), the UI's
/// single instance and its arguments (docs/app-ui.md).
/// </summary>
public static class Contract
{
    /// <summary>
    /// The protocol's version this build speaks, which each side's hello carries (docs/app-pipe.md "The Handshake").
    /// It is raised by each change to what crosses the pipe. It is here and not in the messages' hierarchies, since
    /// each hello's own <c>Version</c> would hide it there.
    /// </summary>
    public const int ProtocolVersion = 40;

    /// <summary>
    /// The pipe's name, which the background app serves and the UI opens: the same in every Windows session
    /// (docs/app-pipe.md "The Pipe"), since <c>CurrentUserOnly</c> and <c>FirstPipeInstance</c>, not the name, protect
    /// the pipe.
    /// </summary>
    public const string PipeName = "Mags.BackgroundApp";

    /// <summary>
    /// The named mutex the running UI holds until it exits, which the background app waits on before it applies an
    /// update; <c>Local\</c> is the player's own session.
    /// </summary>
    public const string UiMutexName = @"Local\MagsUI";

    /// <summary>
    /// The UI executable's argument that starts it for the overlay alone, with no window: it shows the overlay if the
    /// background app says so as it connects, and ends if not.
    /// </summary>
    public const string OverlayArgument = "--overlay";

    /// <summary>
    /// The UI executable's argument that opens the settings window at a page, followed by the page's name
    /// (<see cref="SettingsPageNames"/>), so that a tray item can open a page when no UI is connected.
    /// </summary>
    public const string PageArgument = "--page";

    /// <summary>
    /// The UI executable's argument that opens the page given with <see cref="PageArgument"/> at a section, followed by
    /// the section's name (<see cref="KeySection"/>), so that a tray item opens Key Bindings at its keys.
    /// </summary>
    public const string SectionArgument = "--section";

    /// <summary>
    /// The UI executable's argument that opens the settings window without activating it, as the background app
    /// opens it by itself while the game's window is the foreground window, so that a key meant for the game never
    /// reaches the window (GAME-20).
    /// </summary>
    public const string NoActivateArgument = "--no-activate";

    /// <summary>
    /// The UI executable's argument that opens the report window in place of the settings window, as the tray's "Report"
    /// starts the UI when none is connected (docs/report-window.md).
    /// </summary>
    public const string ReportArgument = "--report";

    /// <summary>
    /// The UI executable's argument that opens the report window at its unplaced entries' page, as the tray's "Label
    /// entries" starts the UI when none is connected (docs/report-window.md).
    /// </summary>
    public const string UnplacedArgument = "--unplaced";
}
