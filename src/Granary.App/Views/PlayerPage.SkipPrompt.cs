using Granary.App.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;

namespace Granary.App.Views;

// The skip pill: its confirmation ("Intro skipped"), read out as the pill appears, and the focus it takes and gives up.
public sealed partial class PlayerPage
{
    private void AnnounceSkipCaption() => Announcer.Announce(this, ViewModel.SkipCaption, "SkipPrompt");

    // The skip pill takes focus as it appears, as the intro pill of Silo's TV app does (TvIntroAutoSkipBanner's autoFocus).
    // Enter, a remote's OK and a game controller's A then press what the viewer sees focus on. Asked a turn later, once the
    // prompt shows. Never the Skip Intro that comes back with the controls after its time ran out: Silo's design for intro
    // skipping has it take no focus, as the web's untimed offer.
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
