using Mags.Protocol;

namespace Mags.App;

/// <summary>
/// What a front end asks of the background app (docs/app-wiring.md "The Wiring"): the tray's menu today, and the overlay
/// later, so that it names commands, not menu items. Each may be called on a front end's own thread: the work is
/// posted to the dispatcher, so that state stays there.
/// </summary>
internal interface IAppCommands
{
    /// <summary>Whether the app starts with Windows, as the setting last written says.</summary>
    bool StartsWithWindows { get; }

    /// <summary>Turns starting with Windows over.</summary>
    void ToggleStartWithWindows();

    /// <summary>
    /// Whether voice failed to load, is not being loaded now and no button is being picked, so that the menu offers "Try
    /// voice again" (docs/voice.md "Loading Voice"). A clip missing is not offered it, since nothing in the app makes one.
    /// </summary>
    bool OffersVoiceAgain { get; }

    /// <summary>
    /// Loads voice again, with the settings read again, and has the speaker check its clips again,
    /// after a failure the player has fixed or files placed meanwhile.
    /// </summary>
    void TryVoiceAgain();

    /// <summary>
    /// Whether telemetry's setup check finds a line of <c>user.cfg</c> or the variable missing, so that the menu offers
    /// "Switch on telemetry", which opens the settings window at Game Telemetry.
    /// </summary>
    bool OffersTelemetry { get; }

    /// <summary>Whether the callouts are switched on, so that the menu's "Callouts" shows its check mark.</summary>
    bool CalloutsOn { get; }

    /// <summary>Switches the callouts on or off, and keeps the choice.</summary>
    void ToggleCallouts();

    /// <summary>Whether the debriefs are switched on, so that the menu's "Debriefs" shows its check mark.</summary>
    bool DebriefsOn { get; }

    /// <summary>Switches the debriefs on or off, and keeps the choice.</summary>
    void ToggleDebriefs();

    /// <summary>Whether Mags's remarks are switched on, so that the menu's "Remarks" shows its check mark.</summary>
    bool RemarksOn { get; }

    /// <summary>Switches Mags's remarks on or off, and keeps the choice.</summary>
    void ToggleRemarks();

    /// <summary>
    /// Whether the universe's file is missing, refused or from another build of the game, so that the menu offers "Update game data"
    /// (docs/locations.md "Knowing When to Update").
    /// </summary>
    bool PlacesNeedUpdate { get; }

    /// <summary>Opens the UI executable's window, or brings it forward when it is open (ADR 0043).</summary>
    void OpenSettings();

    /// <summary>
    /// Opens the settings window at <paramref name="page"/>'s page and section, as the menu's setup items do
    /// (docs/app.md "The Tray Icon"), or shows it in the window open.
    /// </summary>
    void OpenSettingsAt(AppMessage.ShowPage page);

    /// <summary>Whether the overlay's switch is on, so that the menu's "Overlay" shows its check mark.</summary>
    bool OverlayOn { get; }

    /// <summary>
    /// Turns the overlay's switch over, and keeps the choice (docs/overlay.md "The Switch"): on, the UI follows the game
    /// and the hotkey is registered; off, neither.
    /// </summary>
    void ToggleOverlay();

    /// <summary>A press of the overlay's hotkey, which the UI's overlay takes while the game runs.</summary>
    void OverlayHotkeyPressed();

    /// <summary>The tray's window exists, so that the overlay's hotkey the settings hold is registered on it.</summary>
    void TrayReady();

    /// <summary>
    /// The version of the update downloaded, while the game isn't running and none is being applied, so that the menu
    /// offers "Update to" it; null otherwise (docs/app-install.md "Updates").
    /// </summary>
    string? UpdateOffered { get; }

    /// <summary>
    /// Applies the update downloaded: closes the UI, shuts the app down, and lets Velopack apply the update and start the
    /// app again.
    /// </summary>
    void ApplyUpdate();

    /// <summary>Opens the app's data folder for the player.</summary>
    void OpenDataFolder();

    /// <summary>Opens the report window, starting the UI when none is connected.</summary>
    void OpenReport();

    /// <summary>Opens the report window at its unplaced entries' page, starting the UI when none is connected.</summary>
    void OpenLabelling();

    /// <summary>Stops the app, without waiting for it.</summary>
    void Quit();

    /// <summary>
    /// Windows is ending the session or closing the console: stops the app and returns once it has stopped, for up to
    /// 5 seconds, since Windows ends the process once this returns.
    /// </summary>
    void EndSession();
}
