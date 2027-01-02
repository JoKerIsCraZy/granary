using System.ComponentModel;
using Granary.Core.ViewModels.Player.Companion;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.System;

namespace Granary.App.Views;

// Silo's Watch Companion (Controls/Companion), at the right of the picture as on the web player. It stays while the controls
// come and go, and never pauses or plays. Back closes it before anything else of the player's, and as Playing Next opens it goes.
public sealed partial class PlayerPage
{
    private const double CompanionWidth = 372;
    private const double CompanionEdge = 12;
    private const double CompanionTop = 72;

    // Room for the controls under it, also while they are higher than this.
    private const double CompanionLeastFoot = 96;

    // What stands at the right of the picture, as its markup says: the cards at the top, and the skip pill at the bottom.
    private double _cardsEdge;
    private double _pillEdge;

    public WatchCompanionViewModel Companion { get; } = App.Services.GetRequiredService<WatchCompanionViewModel>();

    private void InitializeCompanion()
    {
        _cardsEdge = RightPanels.Margin.Right;
        _pillEdge = SkipPrompt.Margin.Right;
        Companion.IsCompact = IsCompact;
        RegisterPropertyChangedCallback(IsCompactProperty, (_, _) => Companion.IsCompact = IsCompact);
        Companion.PropertyChanged += OnCompanionChanged;
        SizeChanged += (_, _) => PlaceCompanion();
        BottomBar.SizeChanged += (_, _) => PlaceCompanion();
        ViewModel.AttachCompanion(Companion);
    }

    private void StopCompanion() => Companion.PropertyChanged -= OnCompanionChanged;

    private void OnCompanionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WatchCompanionViewModel.IsVisible))
        {
            ShowCompanion();
        }
    }

    private void ShowCompanion()
    {
        bool shows = Companion.IsVisible;
        if (shows)
        {
            // Made as it first opens: most titles are watched without it.
            if (CompanionPane is null)
            {
                FindName(nameof(CompanionPane));
            }
            CompanionPane!.Visibility = Visibility.Visible;
            PlaceCompanion();
            DispatcherQueue.TryEnqueue(() =>
            {
                if (Companion.IsVisible && !HasOpenMenu() && !IsPanelOpen)
                {
                    CompanionPane.FocusStart(_lastInputWasKey ? FocusState.Keyboard : FocusState.Programmatic);
                }
            });
        }
        else if (CompanionPane is { } pane)
        {
            TakeFocusFromCompanion();
            pane.Visibility = Visibility.Collapsed;
        }
        AutomationProperties.SetItemStatus(CompanionButton, CompanionStatus(shows));
        MakeRoomForCompanion();
        ShowPartyPanel(_areControlsVisible);
    }

    // Between the top bar and the controls; a narrow window leaves it an edge on either side.
    private void PlaceCompanion()
    {
        if (CompanionPane is not { } pane)
        {
            return;
        }
        pane.Width = Math.Min(CompanionWidth, Math.Max(0, ActualWidth - 2 * CompanionEdge));
        pane.Margin = new Thickness(0, CompanionTop, CompanionEdge, Math.Max(CompanionLeastFoot, BottomBar.ActualHeight));
        MakeRoomForCompanion();
    }

    // The sync card and the skip pill stand beside it, not under it.
    private void MakeRoomForCompanion()
    {
        double room = Companion.IsVisible && CompanionPane is { } pane ? pane.Width + 2 * CompanionEdge : 0;
        RightPanels.Margin = EndingAt(RightPanels.Margin, Math.Max(_cardsEdge, room));
        SkipPrompt.Margin = EndingAt(SkipPrompt.Margin, Math.Max(_pillEdge, room));
        PlanChangeMark.Margin = EndingAt(PlanChangeMark.Margin, Math.Max(_pillEdge, room));

        static Thickness EndingAt(Thickness margin, double right) => new(margin.Left, margin.Top, right, margin.Bottom);
    }

    private bool HasFocusInCompanion() =>
        CompanionPane is { Visibility: Visibility.Visible } pane && XamlRoot is { } root
        && FocusManager.GetFocusedElement(root) is DependencyObject focused && IsWithin(focused, pane);

    // Wherever the focus is, and in full screen too, which the next Esc leaves. Backspace still deletes in the question, and a
    // menu or a dialog over the companion closes first. Its button shows with the controls, for the focus to go back to.
    private bool ClosesCompanion(KeyRoutedEventArgs e)
    {
        if (!Companion.IsVisible || !IsBack(e.Key) || HasModifier() || HasOpenMenu() || IsPanelOpen
            || (e.Key == VirtualKey.Back && FocusManager.GetFocusedElement(XamlRoot) is TextBox))
        {
            return false;
        }
        _fullScreen.ForgetEscape();
        if (!e.KeyStatus.WasKeyDown)
        {
            CloseCompanion();
        }
        return true;
    }

    private void CloseCompanion()
    {
        ShowControls();
        TakeFocusFromCompanion();
        Companion.CloseCommand.Execute(null);
    }

    // Before the panel, or the section with the focus, goes: WinUI would hand the focus to whatever comes next on the page.
    private void TakeFocusFromCompanion()
    {
        if (HasFocusInCompanion() && !(IsShown(CompanionButton) && CompanionButton.Focus(_lastInputWasKey ? FocusState.Keyboard : FocusState.Programmatic)))
        {
            Focus(FocusState.Programmatic);
        }
    }

    // The pointer where the cursor and the controls may hide under it: over the picture, not over the panel a viewer reads in.
    private Point? PointerOverPicture()
    {
        if (PointerInPage() is not { } point)
        {
            return null;
        }
        return Companion.IsVisible && CompanionPane is { } pane
            && pane.TransformToVisual(this).TransformBounds(new Rect(0, 0, pane.ActualWidth, pane.ActualHeight)).Contains(point)
            ? null
            : point;
    }

    private static string CompanionStatus(bool isOpen) =>
        isOpen ? Granary.Core.Texts.AppText.Get("web.player.companion.title") : "";
}
