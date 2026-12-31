using System.Numerics;
using Granary.App.Controls;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;

namespace Granary.App.Views;

// The skip pill's confirmation ("Intro skipped"), read out when its pill appears, and the line above it ("20% ·
// Detected"): both shaded so that they stay readable where the picture behind them is bright. The web player's drop
// shadow is fainter; on a white corner its line disappears.
public sealed partial class PlayerPage
{
    private void InitializeSkipPrompt()
    {
        Shade(SkipProvenanceText, SkipProvenanceShade);
        Shade(SkipCaptionText, SkipCaptionShade);
    }

    private static void Shade(TextBlock text, Canvas shade)
    {
        var compositor = ElementCompositionPreview.GetElementVisual(text).Compositor;
        var shadow = compositor.CreateDropShadow();
        shadow.Mask = text.GetAlphaMask();
        shadow.Color = Colors.Black;
        shadow.Opacity = 0.85f;
        shadow.BlurRadius = 6;
        shadow.Offset = new Vector3(0, 1, 0);
        var visual = compositor.CreateSpriteVisual();
        visual.Shadow = shadow;
        text.SizeChanged += (_, e) => visual.Size = e.NewSize.ToVector2();
        ElementCompositionPreview.SetElementChildVisual(shade, visual);
    }

    private void AnnounceSkipCaption() => Announcer.Announce(this, ViewModel.SkipCaption, "SkipPrompt");

    // The skip pill takes focus as it appears, as the intro pill of Silo's TV app does (TvIntroAutoSkipBanner's autoFocus). Enter, a remote's OK and a game controller's A then press what the viewer
    // sees focus on. Asked a turn later, once the prompt shows. Never the Skip Intro that comes back with the controls after
    // its time ran out: Silo's design for intro skipping has it take no focus, as the web's untimed offer.
    private void FocusPromptSoon() => DispatcherQueue.TryEnqueue(() => FocusPrompt(fromControls: false));

    // Only from the picture: a control the viewer is on, an open menu, a panel and the marker editor keep focus, so OK
    // there never turns into a skip. The prompt gets it when the controls hide (RestFocus), unless the viewer is
    // seeking, as in the TV app's mayTakeFocus. A key or a pad shows the focus ring.
    private bool FocusPrompt(bool fromControls)
    {
        if (!IsLoaded || IsCompact || ShowsNextUpScreen || XamlRoot is not { } root || HasOpenMenu() || IsPanelOpen
            || SeekBar.IsDragging || _padSeekOrigin is not null)
        {
            return false;
        }
        if (!fromControls && FocusManager.GetFocusedElement(root) is DependencyObject focused && !ReferenceEquals(focused, this)
            && IsWithin(focused, this) && IsShown(focused))
        {
            return false;
        }
        return ViewModel.HasSkipPrompt && !ViewModel.IsSkipPromptWithControls
            && SkipButton.Focus(_lastInputWasKey ? FocusState.Keyboard : FocusState.Programmatic);
    }

    // The timed pill whose time ran out with the controls up stays as the offer without a timer, and gives up the focus it
    // had, as the web's IntroSkipButton blurs: the next OK then shows the controls' focus, not a skip.
    private void ReleaseExpiredPrompt()
    {
        if (FocusedPrompt() is not null)
        {
            Focus(FocusState.Programmatic);
        }
    }

    // Focus leaves the controls for where it rests: a prompt that shows, else the picture.
    private void RestFocus()
    {
        if (!FocusPrompt(fromControls: true))
        {
            Focus(FocusState.Programmatic);
        }
    }

    // The skip pill's button while it has focus. The arrows and a pad's D-pad go on as on the
    // picture while it has focus: Left and Right seek, Up brings the bar.
    private ButtonBase? FocusedPrompt() =>
        FocusManager.GetFocusedElement(XamlRoot) is ButtonBase button && IsWithin(button, SkipPrompt) ? button : null;
}
