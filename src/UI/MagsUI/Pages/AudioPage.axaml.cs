using Avalonia.Controls;

namespace MagsUI.Pages;

/// <summary>Audio: the microphone and the playback device, whether the clips are in place, and the Callouts, Debriefs and Remarks switches, kept in step with the tray's through the background app.</summary>
internal sealed partial class AudioPage : UserControl
{
    public AudioPage() => InitializeComponent();
}
