using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls;

/// <summary>
/// Keyboard focus in a sideways row with one marked card: Up or Down into the row lands on that card, as the TV app's episode
/// rail starts on the episode its page is about.
/// </summary>
internal static class RowFocus
{
    /// <summary>
    /// Only an arrow that comes from outside the row: within it, Left and Right go card by card. A marked card scrolled out of
    /// the cards the repeater keeps is made again and brought to the middle, as MainWindow's CardInList finds a card.
    /// </summary>
    /// <param name="index">The marked card's place in the list the repeater shows; null for none.</param>
    public static void LandOn(ItemsRepeater items, int? index, GettingFocusEventArgs args)
    {
        if (args.Direction is not (FocusNavigationDirection.Up or FocusNavigationDirection.Down)
            || (args.OldFocusedElement is { } old && IsWithin(old, items)) || index is not { } place)
        {
            return;
        }
        var marked = items.TryGetElement(place);
        if (marked is null)
        {
            marked = items.GetOrCreateElement(place);
            marked.StartBringIntoView(new BringIntoViewOptions { HorizontalAlignmentRatio = 0.5, AnimationDesired = false });
        }
        if (!ReferenceEquals(args.NewFocusedElement, marked))
        {
            args.TrySetNewFocusedElement(marked);
        }
    }

    /// <summary>The focused element is in <paramref name="container"/>.</summary>
    public static bool IsIn(UIElement container) =>
        container.XamlRoot is { } root && FocusManager.GetFocusedElement(root) is DependencyObject focused && IsWithin(focused, container);

    public static bool IsWithin(DependencyObject element, UIElement container)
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
