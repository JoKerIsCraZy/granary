using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls;

/// <summary>
/// The focus of an item whose element an <see cref="ItemsRepeater"/> clears, to give back to the item when its list still has
/// it: it was taken out and put in again elsewhere (Core's <c>RepeaterList.Reinsert</c>), or replaced where it is. Until
/// then the focus is on the first item the repeater has made, where it puts the focus of any element it clears, and the next
/// key would act on that one.
/// </summary>
internal sealed class ItemFocus
{
    private readonly XamlRoot _root;
    // The way down from the item's element to the part that had the focus, by child index: a template's elements all have it.
    private readonly List<int> _part = [];

    private ItemFocus(XamlRoot root, UIElement element, DependencyObject focused)
    {
        _root = root;
        IsKeyboard = focused is Control { FocusState: FocusState.Keyboard };
        for (var at = focused; !ReferenceEquals(at, element) && VisualTreeHelper.GetParent(at) is { } parent; at = parent)
        {
            int count = VisualTreeHelper.GetChildrenCount(parent);
            _part.Insert(0, Enumerable.Range(0, count).FirstOrDefault(i => ReferenceEquals(VisualTreeHelper.GetChild(parent, i), at), -1));
        }
    }

    /// <summary>The focus shows, as a key, a remote or a controller put it; a click's does not.</summary>
    public bool IsKeyboard { get; }

    /// <summary>The focus in <paramref name="element"/> as the repeater clears it (<c>ElementClearing</c>); null when it is elsewhere.</summary>
    public static ItemFocus? In(UIElement element) =>
        element.XamlRoot is { } root && FocusManager.GetFocusedElement(root) is DependencyObject focused && MediaGrid.IsWithin(focused, element)
            ? new ItemFocus(root, element, focused)
            : null;

    /// <summary>
    /// Once the list's change is laid out, focuses the same part of the item <paramref name="isItem"/> knows, wherever it is now;
    /// <paramref name="whenGone"/> runs instead when the list no longer has it.
    /// </summary>
    public void ReturnTo(ItemsRepeater items, Func<object, bool> isItem, Action? whenGone = null) =>
        items.DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            int count = items.ItemsSourceView?.Count ?? 0;
            int index = Enumerable.Range(0, count).FirstOrDefault(i => isItem(items.ItemsSourceView!.GetAt(i)), -1);
            if (index < 0)
            {
                whenGone?.Invoke();
            }
            else if (items.IsLoaded && !IsElsewhere(items))
            {
                FocusItem(items, index);
            }
        });

    // Focus the viewer moved out of the list meanwhile stays there. One that went nowhere is on something around the list.
    private bool IsElsewhere(ItemsRepeater items) =>
        FocusManager.GetFocusedElement(_root) is UIElement focused and not FrameworkElement { IsLoaded: false }
        && !MediaGrid.IsWithin(focused, items) && !MediaGrid.IsWithin(items, focused);

    // The keyboard's focus is brought into view with its item. A click's is not seen, and must not scroll what the viewer
    // is looking at: an item not made at its new place goes without.
    private void FocusItem(ItemsRepeater items, int index)
    {
        items.UpdateLayout();
        if ((IsKeyboard ? items.GetOrCreateElement(index) : items.TryGetElement(index)) is { } element)
        {
            (PartOf(element) ?? element as Control)?.Focus(IsKeyboard ? FocusState.Keyboard : FocusState.Pointer);
        }
    }

    private Control? PartOf(DependencyObject element)
    {
        foreach (int child in _part)
        {
            if (child < 0 || child >= VisualTreeHelper.GetChildrenCount(element))
            {
                return null;
            }
            element = VisualTreeHelper.GetChild(element, child);
        }
        return element as Control;
    }
}
