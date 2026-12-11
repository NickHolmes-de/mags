using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Mags.Game.Input;
using Mags.Logging;
using Mags.Protocol;
using Mags.Voice.Native;

namespace Mags.App.Native;

/// <summary>
/// The tray icon and its menu, on a hidden top-level window of the app's own with its own message loop
/// (docs/app.md "The Tray Icon"). The window is top-level, not message-only, so that it receives
/// <c>TaskbarCreated</c>, which tells it to add the icon again after Explorer restarts, and
/// <c>WM_QUERYENDSESSION</c> and <c>WM_ENDSESSION</c>. <see cref="Run"/> blocks on the thread that calls it, the
/// UI thread. It changes no state of the app: a click is handed to the app's commands, which post it to the
/// dispatcher, and <see cref="SetTooltip"/> and <see cref="Close"/> may be called from any thread. The overlay's
/// hotkey is registered on it, and a press read both from <c>WM_HOTKEY</c> and through the process's Raw Input reader,
/// since the game blocks the first while it has the focus (docs/app-hotkey.md).
/// </summary>
internal sealed class TrayWindow(AppLog log, RawInputReader rawInput) : ITray
{
    private const string ClassName = "Mags.TrayWindow";
    private const uint IconId = 1;
    private const uint CallbackMessage = NativeMethods.WM_APP + 1;
    private const uint TooltipMessage = NativeMethods.WM_APP + 2;
    private const uint RegisterHotkeyMessage = NativeMethods.WM_APP + 3;
    private const uint UnregisterHotkeyMessage = NativeMethods.WM_APP + 4;
    private const uint StatusItemId = 100;

    /// <summary>How long a registration waits for the window's thread, in milliseconds, as while it shows the menu.</summary>
    private const uint HotkeyWait = 2000;

    // What the window procedure answers a registration with; 0 is a window gone or a wait that ended.
    private const nint HotkeyRegistered = 1;
    private const nint HotkeyTaken = 2;
    private const nint HotkeyFailed = 3;

    /// <summary>The characters of a status line copied onto the stack for the menu, its null character included.</summary>
    private const int StatusLineRoom = 512;

    private readonly AppLog _log = log;
    private readonly RawInputReader _rawInput = rawInput;

    // Whether a key event or a WM_HOTKEY is a new press, so that one seen by both paths counts once.
    private readonly HotkeyPresses _presses = new();

    // The keyboard's listener while a hotkey is registered; used by Register and Unregister, which the dispatcher
    // calls one at a time.
    private RawInputListener? _keys;

    // The combination registered, so that a refused one gives the matcher it back; used as _keys is.
    private Hotkey? _hotkey;

    // Written by SetTooltip on any thread and read on the UI thread, so that the UI thread sees the newest text.
    private volatile string _tooltip = string.Empty;
    private nint _window;
    private int _closing;
    private uint _taskbarCreated;

    // The ID the hotkey held is registered under, 1 or 2, so that a new one is registered before the old is let go;
    // 0 for none. Used on the UI thread alone.
    private int _hotkeyId;

    // The number of the request the app waits for. A request carries its number, and the window procedure carries out
    // only the one awaited, so that one whose wait ended, which Windows still delivers, changes nothing.
    private int _hotkeyRequest;

    // Whether the app holds a hotkey, as its last request left it, so that a press of one an unanswered request was
    // to let go toggles nothing.
    private volatile bool _hotkeyWanted;

    // Kept in a field so that the delegate the window class points to is never collected.
    private NativeMethods.WindowProc? _procedure;

    // Set by Run, before the window exists, so that the window procedure never sees it unset.
    private IAppCommands? _commands;

    /// <summary>The menu's items, by the id the menu returns.</summary>
    internal enum MenuItem
    {
        /// <summary>Not an item: the menu was closed without a choice.</summary>
        None = 0,

        StartWithWindows = 1,
        OpenDataFolder = 2,
        Quit = 3,
        Report = 4,
        LabelEntries = 5,
        TryVoiceAgain = 6,
        PickButtons = 7,
        Callouts = 8,
        Debriefs = 9,
        SetUpVoice = 10,
        UpdatePlaces = 11,
        Settings = 12,
        Overlay = 13,
        Update = 14,
        SwitchOnTelemetry = 15,
        Remarks = 16,
    }

    /// <summary>
    /// The settings window's page, and its section where it has them, a setup item of the menu opens
    /// (docs/app.md "The Tray Icon"); null for an item that opens none.
    /// </summary>
    internal static AppMessage.ShowPage? PageOf(MenuItem item) => item switch
    {
        MenuItem.SetUpVoice => new(SettingsPage.VoiceFiles),
        MenuItem.PickButtons => new(SettingsPage.KeyBindings, KeySection.PushToTalk),
        MenuItem.UpdatePlaces => new(SettingsPage.GameData),
        MenuItem.SwitchOnTelemetry => new(SettingsPage.GameTelemetry),
        _ => null,
    };

    /// <summary>
    /// Creates the window and the icon, and runs the message loop until the window is closed. The player's choices
    /// go to <paramref name="commands"/>, on the UI thread.
    /// </summary>
    /// <exception cref="Win32Exception">The window class or the window can't be created.</exception>
    public void Run(string tooltip, IAppCommands commands)
    {
        _tooltip = tooltip;
        _commands = commands;
        _procedure = WindowProcedure;
        var instance = NativeMethods.GetModuleHandle(null);
        var className = Marshal.StringToHGlobalUni(ClassName);
        try
        {
            var windowClass = new NativeMethods.WindowClass
            {
                Size = (uint)Unsafe.SizeOf<NativeMethods.WindowClass>(),
                Procedure = Marshal.GetFunctionPointerForDelegate(_procedure),
                Instance = instance,
                ClassName = className,
            };
            if (NativeMethods.RegisterClass(in windowClass) == 0)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            _taskbarCreated = NativeMethods.RegisterWindowMessage("TaskbarCreated");
            var window = NativeMethods.CreateWindow(0, className, "Mags", 0, 0, 0, 0, 0, 0, 0, instance, 0);
            if (window == 0)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            // Both the window and the flag are exchanged, each a full fence, so that a Close on another thread
            // either sees the window or is seen here.
            Interlocked.Exchange(ref _window, window);
            if (Volatile.Read(ref _closing) != 0)
            {
                Post(window, NativeMethods.WM_CLOSE);
            }

            Notify(NativeMethods.NIM_ADD);

            // The window exists, so that the app can register the overlay's hotkey on it.
            commands.TrayReady();
            while (NativeMethods.GetMessage(out var message, 0, 0, 0) > 0)
            {
                NativeMethods.DispatchMessage(in message);
            }
        }
        finally
        {
            Volatile.Write(ref _window, 0);
            Marshal.FreeHGlobal(className);
        }
    }

    /// <summary>
    /// Shows <paramref name="text"/> as the icon's tooltip, and as the menu's first line.
    /// </summary>
    public void SetTooltip(string text)
    {
        _tooltip = text;
        var window = Volatile.Read(ref _window);
        if (window != 0)
        {
            Post(window, TooltipMessage);
        }
    }

    /// <summary>
    /// Closes the window, which removes the icon and ends <see cref="Run"/>. Called before the window exists, it is
    /// kept, and <see cref="Run"/> closes the window as soon as it has created it.
    /// </summary>
    public void Close()
    {
        Interlocked.Exchange(ref _closing, 1);
        var window = Volatile.Read(ref _window);
        if (window != 0)
        {
            Post(window, NativeMethods.WM_CLOSE);
        }
    }

    /// <summary>
    /// Registers the overlay's hotkey on the window, with <c>MOD_NOREPEAT</c>, on the window's own thread, as Windows
    /// requires, by a message sent to it (DATA-27): its key's scan code, by its place on the keyboard, mapped to the
    /// layout's virtual key. The one held before is let go only once the new one is registered.
    /// </summary>
    public HotkeyRegistration Register(Hotkey hotkey)
    {
        ArgumentNullException.ThrowIfNull(hotkey);
        var window = Volatile.Read(ref _window);
        if (window == 0 || GameKeys.Of(hotkey.Key) is not { } key)
        {
            return HotkeyRegistration.Failed;
        }

        var virtualKey = NativeMethods.MapVirtualKey(key.Code | (key.IsExtended ? 0xE000u : 0u), NativeMethods.MAPVK_VSC_TO_VK_EX);
        if (virtualKey == 0)
        {
            return HotkeyRegistration.Failed;
        }

        var modifiers = NativeMethods.MOD_NOREPEAT
            | (hotkey.Ctrl ? NativeMethods.MOD_CONTROL : 0)
            | (hotkey.Alt ? NativeMethods.MOD_ALT : 0)
            | (hotkey.Shift ? NativeMethods.MOD_SHIFT : 0)
            | (hotkey.Win ? NativeMethods.MOD_WIN : 0);
        // The matcher takes the combination first, so that a press as soon as Windows has it is counted, and gets the one
        // held back when Windows refuses it. The virtual key is at most 0xFF, so that the request's number fits above it.
        _presses.Set(hotkey);
        var registration = Send(window, RegisterHotkeyMessage, modifiers, (nint)(virtualKey & 0xFF)) switch
        {
            HotkeyRegistered => HotkeyRegistration.Registered,
            HotkeyTaken => HotkeyRegistration.Taken,
            _ => HotkeyRegistration.Failed,
        };
        if (registration == HotkeyRegistration.Registered)
        {
            _hotkeyWanted = true;
            _hotkey = hotkey;
            ListenToKeys();
        }
        else
        {
            _presses.Set(_hotkey);
        }

        return registration;
    }

    /// <summary>Lets go of the overlay's hotkey, on the window's own thread, and stops reading the keyboard for it.</summary>
    public void Unregister()
    {
        _hotkeyWanted = false;
        _hotkey = null;
        _presses.Clear();
        if (_keys is { } keys)
        {
            _keys = null;
            if (!keys.Leave())
            {
                _log.Warning("The overlay hotkey's reader did not end in time, and is left to end on its own");
            }
        }

        var window = Volatile.Read(ref _window);
        if (window != 0)
        {
            Send(window, UnregisterHotkeyMessage, 0, 0);
        }
    }

    /// <summary>
    /// Reads the keyboard through the process's Raw Input reader, unless it is read already, so that a press reaches the
    /// app while the game, which blocks <c>WM_HOTKEY</c>, has the focus. Every key goes to <see cref="HotkeyPresses"/>,
    /// which drops at once any key but the combination's and the modifiers' (DATA-27). A reader that can't start is
    /// logged, and the hotkey still works outside the game.
    /// </summary>
    private void ListenToKeys()
    {
        if (_keys is not null)
        {
            return;
        }

        try
        {
            _keys = _rawInput.ListenToKeys((scanCode, extended, down) =>
            {
                if (_presses.Key(scanCode, extended, down))
                {
                    _commands?.OverlayHotkeyPressed();
                }
            });
        }
        catch (Win32Exception e)
        {
            _log.Warning($"The overlay's hotkey can't be read while the game has the focus, since Raw Input failed: error {e.NativeErrorCode}");
        }
        catch (ObjectDisposedException)
        {
            // The app is ending, and its reader with it.
        }
    }

    /// <summary>
    /// Sends a request to the window with its number above the low byte of <paramref name="lParam"/>, and waits for its
    /// answer, for up to <see cref="HotkeyWait"/>; 0 when none came, and then the request is given up, so that the
    /// window carries it out no later.
    /// </summary>
    private nint Send(nint window, uint message, nuint wParam, nint lParam)
    {
        var request = Interlocked.Increment(ref _hotkeyRequest) & 0xFFFF;
        var answered = NativeMethods.SendMessageTimeout(window, message, wParam, lParam | ((nint)request << 8), NativeMethods.SMTO_ABORTIFHUNG, HotkeyWait, out var result);
        if (answered == 0)
        {
            Interlocked.Increment(ref _hotkeyRequest);
            return 0;
        }

        return result;
    }

    /// <summary>On the UI thread: whether <paramref name="lParam"/> carries the number of the request awaited.</summary>
    private bool Awaited(nint lParam) => (int)((lParam >> 8) & 0xFFFF) == (Volatile.Read(ref _hotkeyRequest) & 0xFFFF);

    /// <summary>On the UI thread: registers the hotkey under the ID not in use, then lets the old one go.</summary>
    private nint RegisterOnThread(nint window, uint modifiers, uint virtualKey)
    {
        var id = _hotkeyId == 1 ? 2 : 1;
        if (!NativeMethods.RegisterHotKey(window, id, modifiers, virtualKey))
        {
            return Marshal.GetLastPInvokeError() == NativeMethods.ERROR_HOTKEY_ALREADY_REGISTERED ? HotkeyTaken : HotkeyFailed;
        }

        UnregisterOnThread(window);
        _hotkeyId = id;
        return HotkeyRegistered;
    }

    /// <summary>On the UI thread: lets go of the hotkey held, if one is.</summary>
    private void UnregisterOnThread(nint window)
    {
        if (_hotkeyId != 0)
        {
            NativeMethods.UnregisterHotKey(window, _hotkeyId);
            _hotkeyId = 0;
        }
    }

    /// <summary>
    /// Posts a message to the window; a failure is logged with the last error's code, so that a lost tooltip or close
    /// shows in the log.
    /// </summary>
    private void Post(nint window, uint message)
    {
        if (!NativeMethods.PostMessage(window, message, 0, 0))
        {
            _log.Warning($"A message to the tray window could not be posted: error {Marshal.GetLastPInvokeError()}");
        }
    }

    private nint WindowProcedure(nint window, uint message, nuint wParam, nint lParam)
    {
        // An exception must never cross into Windows.
        try
        {
            if (message == _taskbarCreated && _taskbarCreated != 0)
            {
                Notify(NativeMethods.NIM_ADD);
                return 0;
            }

            switch (message)
            {
                case CallbackMessage:
                    if ((uint)(lParam & 0xFFFF) is NativeMethods.WM_RBUTTONUP or NativeMethods.WM_LBUTTONUP)
                    {
                        ShowMenu(window);
                    }

                    return 0;
                case TooltipMessage:
                    Notify(NativeMethods.NIM_MODIFY);
                    return 0;
                case RegisterHotkeyMessage:
                    return Awaited(lParam) ? RegisterOnThread(window, (uint)wParam, (uint)(lParam & 0xFF)) : HotkeyFailed;
                case UnregisterHotkeyMessage:
                    if (Awaited(lParam))
                    {
                        UnregisterOnThread(window);
                    }

                    return 0;
                case NativeMethods.WM_HOTKEY:
                    // A press of the one combination registered, which only the overlay takes, unless Raw Input saw it
                    // first.
                    if (_hotkeyWanted && _hotkeyId != 0 && (int)wParam == _hotkeyId && _presses.Hotkey())
                    {
                        _commands?.OverlayHotkeyPressed();
                    }

                    return 0;
                case NativeMethods.WM_QUERYENDSESSION:
                    return 1;
                case NativeMethods.WM_ENDSESSION:
                    if (wParam != 0)
                    {
                        _commands?.EndSession();
                    }

                    return 0;
                case NativeMethods.WM_CLOSE:
                    NativeMethods.DestroyWindow(window);
                    return 0;
                case NativeMethods.WM_DESTROY:
                    UnregisterOnThread(window);
                    Notify(NativeMethods.NIM_DELETE);
                    NativeMethods.PostQuitMessage(0);
                    return 0;
                default:
                    return NativeMethods.DefWindowProc(window, message, wParam, lParam);
            }
        }
        catch (Exception e)
        {
            _log.Error("The tray window failed", e);
            return 0;
        }
    }

    private void Notify(uint action)
    {
        var data = new NativeMethods.NotifyIconData
        {
            Size = (uint)Unsafe.SizeOf<NativeMethods.NotifyIconData>(),
            Window = Volatile.Read(ref _window),
            Id = IconId,
            Flags = NativeMethods.NIF_MESSAGE | NativeMethods.NIF_ICON | NativeMethods.NIF_TIP,
            CallbackMessage = CallbackMessage,
            Icon = NativeMethods.LoadIcon(0, NativeMethods.IDI_APPLICATION),
        };
        NativeMethods.SetTip(ref data, _tooltip);
        if (!NativeMethods.ShellNotifyIcon(action, ref data) && action == NativeMethods.NIM_ADD)
        {
            // Explorer may not have its tray yet, as at the start of a Windows session. It then sends
            // TaskbarCreated, which adds the icon again.
            _log.Debug("The tray icon could not be added");
        }
    }

    private void ShowMenu(nint window)
    {
        if (_commands is not { } commands)
        {
            return;
        }

        var menu = NativeMethods.CreatePopupMenu();
        if (menu == 0)
        {
            return;
        }

        try
        {
            // The tooltip's lines, the app's state and voice's, each a status line of its own, copied with its null
            // character onto the stack; a line too long for it, which the app never writes, is passed as a string.
            const uint status = NativeMethods.MF_STRING | NativeMethods.MF_GRAYED | NativeMethods.MF_DISABLED;
            var tooltip = _tooltip;
            Span<char> text = stackalloc char[StatusLineRoom];
            foreach (var range in tooltip.AsSpan().Split('\n'))
            {
                var line = tooltip.AsSpan(range);
                if (line.Length >= StatusLineRoom)
                {
                    NativeMethods.AppendMenu(menu, status, StatusItemId, line.ToString());
                    continue;
                }

                line.CopyTo(text);
                text[line.Length] = '\0';
                NativeMethods.AppendMenuText(menu, status, StatusItemId, text[..(line.Length + 1)]);
            }

            NativeMethods.AppendMenu(menu, NativeMethods.MF_SEPARATOR, 0, null);
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)MenuItem.Report, "Report");
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)MenuItem.LabelEntries, "Label entries");
            NativeMethods.AppendMenu(menu, NativeMethods.MF_SEPARATOR, 0, null);
            if (commands.OffersTelemetry)
            {
                NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)MenuItem.SwitchOnTelemetry, "Switch on telemetry");
            }

            if (commands.OffersVoiceAgain)
            {
                NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)MenuItem.TryVoiceAgain, "Try voice again");
            }

            var callouts = commands.CalloutsOn ? NativeMethods.MF_CHECKED : 0;
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING | callouts, (nuint)MenuItem.Callouts, "Callouts");
            var debriefs = commands.DebriefsOn ? NativeMethods.MF_CHECKED : 0;
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING | debriefs, (nuint)MenuItem.Debriefs, "Debriefs");
            var remarks = commands.RemarksOn ? NativeMethods.MF_CHECKED : 0;
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING | remarks, (nuint)MenuItem.Remarks, "Remarks");
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)MenuItem.PickButtons, "Pick push-to-talk buttons");
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)MenuItem.SetUpVoice, "Set up voice");
            if (commands.PlacesNeedUpdate)
            {
                NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)MenuItem.UpdatePlaces, "Update game data");
            }

            NativeMethods.AppendMenu(menu, NativeMethods.MF_SEPARATOR, 0, null);
            var overlay = commands.OverlayOn ? NativeMethods.MF_CHECKED : 0;
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING | overlay, (nuint)MenuItem.Overlay, "Overlay");
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)MenuItem.Settings, "Settings…");
            var check = commands.StartsWithWindows ? NativeMethods.MF_CHECKED : 0;
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING | check, (nuint)MenuItem.StartWithWindows, "Start with Windows");
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)MenuItem.OpenDataFolder, "Open the data folder");
            NativeMethods.AppendMenu(menu, NativeMethods.MF_SEPARATOR, 0, null);
            if (commands.UpdateOffered is { } version)
            {
                NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)MenuItem.Update, $"Update to {version}");
            }

            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)MenuItem.Quit, "Quit");

            NativeMethods.GetCursorPos(out var point);
            // The menu closes when the player clicks elsewhere only if its window is in the foreground.
            NativeMethods.SetForegroundWindow(window);
            var chosen = NativeMethods.TrackPopupMenu(
                menu,
                NativeMethods.TPM_RIGHTBUTTON | NativeMethods.TPM_RETURNCMD,
                point.X,
                point.Y,
                0,
                window,
                0);
            Post(window, NativeMethods.WM_NULL);
            Choose((MenuItem)chosen, commands);
        }
        finally
        {
            NativeMethods.DestroyMenu(menu);
        }
    }

    /// <summary>Hands the menu's <paramref name="item"/> to the command it stands for; none for <see cref="MenuItem.None"/>.</summary>
    internal static void Choose(MenuItem item, IAppCommands commands)
    {
        switch (item)
        {
            case MenuItem.SetUpVoice or MenuItem.PickButtons or MenuItem.UpdatePlaces or MenuItem.SwitchOnTelemetry:
                commands.OpenSettingsAt(PageOf(item)!);
                break;
            case MenuItem.StartWithWindows:
                commands.ToggleStartWithWindows();
                break;
            case MenuItem.OpenDataFolder:
                commands.OpenDataFolder();
                break;
            case MenuItem.Report:
                commands.OpenReport();
                break;
            case MenuItem.LabelEntries:
                commands.OpenLabelling();
                break;
            case MenuItem.TryVoiceAgain:
                commands.TryVoiceAgain();
                break;
            case MenuItem.Callouts:
                commands.ToggleCallouts();
                break;
            case MenuItem.Debriefs:
                commands.ToggleDebriefs();
                break;
            case MenuItem.Remarks:
                commands.ToggleRemarks();
                break;
            case MenuItem.Settings:
                commands.OpenSettings();
                break;
            case MenuItem.Overlay:
                commands.ToggleOverlay();
                break;
            case MenuItem.Quit:
                commands.Quit();
                break;
            case MenuItem.Update:
                commands.ApplyUpdate();
                break;
        }
    }
}
