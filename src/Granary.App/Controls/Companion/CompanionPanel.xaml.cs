using Granary.Core.ViewModels.Player.Companion;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls.Companion;

/// <summary>The Watch Companion's panel. The player's page opens and closes it, and keeps its own keys while the focus is elsewhere.</summary>
public sealed partial class CompanionPanel : UserControl
{
    public CompanionPanel() => InitializeComponent();

    public WatchCompanionViewModel? ViewModel
    {
        get;
        set
        {
            field = value;
            Bindings.Update();
        }
    }

    public bool IsOn(CompanionTab tab, bool isOpen, string name) => isOpen && tab.ToString() == name;

    /// <summary>Moves the focus into the panel: to the chosen tab, or to Close where there is nothing to choose.</summary>
    public void FocusStart(FocusState state)
    {
        // The panel was just made or shown: a tab takes the focus only once it is laid out.
        UpdateLayout();
        if (ViewModel is not { HasTabs: true } || !Tabs.FocusChosen(state))
        {
            CloseButton.Focus(state);
        }
    }

    /// <summary>An arrow's way out of a control that would keep it, to what lies there in the same panel.</summary>
    internal static void MoveFocusFrom(DependencyObject element, FocusNavigationDirection way)
    {
        if (PanelAround(element) is { } panel)
        {
            FocusManager.TryMoveFocus(way, new FindNextElementOptions { SearchRoot = panel });
        }
    }

    // What was pressed may go with its press ("Try again", a page of earlier episodes): the focus stays in the panel then,
    // rather than landing on the player's controls.
    private void OnLosingFocus(UIElement sender, LosingFocusEventArgs args)
    {
        if (Visibility == Visibility.Visible && args.OldFocusedElement is { } old && args.NewFocusedElement is { } next
            && PanelAround(next) != this && !IsShown(old))
        {
            args.TrySetNewFocusedElement(ViewModel is { HasTabs: true } ? Tabs.Chosen : CloseButton);
        }
    }

    private bool IsShown(DependencyObject element)
    {
        for (DependencyObject? current = element; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (ReferenceEquals(current, this))
            {
                return true;
            }
            if (current is UIElement { Visibility: Visibility.Collapsed })
            {
                return false;
            }
        }
        return false;
    }

    private static CompanionPanel? PanelAround(DependencyObject element)
    {
        for (DependencyObject? current = element; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (current is CompanionPanel panel)
            {
                return panel;
            }
        }
        return null;
    }
}
