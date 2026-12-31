using Granary.Core.ViewModels.Cards;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls;

// A card that had the focus and goes from the list (a download deleted from its ⋮ menu) hands the focus on to the card now
// in its place, or to the last one, so a keyboard, a controller or a remote carries on through the grid rather than losing
// its place, as the Downloads page's rows did; when it was the grid's last card, the page above it says where the focus
// goes (ICardFocusHost). Only when the focus went nowhere: the repeater may have moved it to a card beside it already, and
// focus the viewer moved elsewhere stays there.
public sealed partial class MediaGrid
{
    /// <summary>Focuses the card at <paramref name="index"/> (the last one past the end); false when the grid has none.</summary>
    public bool FocusCardAt(int index, FocusState state)
    {
        int count = Items.ItemsSourceView?.Count ?? 0;
        if (count == 0 || !IsLoaded)
        {
            return false;
        }
        return Items.GetOrCreateElement(Math.Clamp(index, 0, count - 1)) is Control card && card.Focus(state);
    }

    // The card's place is the repeater's while it clears the card: cards before it that came or went since it took the focus
    // have moved it, and the repeater moved its index with them. A card the list still has (a download that sorts elsewhere
    // now) takes the focus along to its new place.
    private void OnElementClearing(ItemsRepeater sender, ItemsRepeaterElementClearingEventArgs args)
    {
        if (XamlRoot is not { } root || ItemFocus.In(args.Element) is not { } focus || sender.GetElementIndex(args.Element) is not (>= 0 and var place))
        {
            return;
        }
        string? id = args.Element is Button { Content: MediaCardView { Card: { IsPlaceholder: false } card } } ? card.Id : null;
        var state = focus.IsKeyboard ? FocusState.Keyboard : FocusState.Programmatic;
        // Found now, while the grid is still in its page.
        var host = FocusHostOf(this);
        focus.ReturnTo(sender, item => id is not null && IdOf(item) == id, whenGone: () => FocusCardAfterRemoval(root, place, state, host));
    }

    private static string? IdOf(object item) => item switch
    {
        LiveCard live => live.Card.Id,
        MediaCard card => card.Id,
        _ => null,
    };

    private void FocusCardAfterRemoval(XamlRoot root, int place, FocusState state, ICardFocusHost? host)
    {
        var focused = FocusManager.GetFocusedElement(root) as DependencyObject;
        bool lost = focused is null || focused is FrameworkElement { IsLoaded: false } || ReferenceEquals(focused, _scroller);
        if (lost && !FocusCardAt(place, state))
        {
            host?.FocusAfterLastCard(this, state);
        }
    }

    private static ICardFocusHost? FocusHostOf(DependencyObject element)
    {
        for (var parent = VisualTreeHelper.GetParent(element); parent is not null; parent = VisualTreeHelper.GetParent(parent))
        {
            if (parent is ICardFocusHost host)
            {
                return host;
            }
        }
        return null;
    }

    /// <summary>Whether <paramref name="element"/> is <paramref name="container"/> or inside it.</summary>
    internal static bool IsWithin(DependencyObject element, UIElement container)
    {
        for (var parent = element; parent is not null; parent = VisualTreeHelper.GetParent(parent))
        {
            if (ReferenceEquals(parent, container))
            {
                return true;
            }
        }
        return false;
    }
}
