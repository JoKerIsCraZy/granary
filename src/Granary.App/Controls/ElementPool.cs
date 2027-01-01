using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls;

/// <summary>
/// Gives an <see cref="ItemsRepeater"/> its elements from a template, or from the one a selector picks, and keeps those it lets
/// go for its next ones: first for the same item, whose element then changes nothing, else the one let go longest ago. WinUI
/// does much the same for a template set on the repeater itself, but ties each element to the template, the template to a pool
/// and the pool to the repeater: every full collection then walked the whole list once for each card it met, half a second to a
/// second and a half after a library was scrolled. One pool belongs to one repeater.
/// <para>
/// The pool holds no element, only a way back to it: the repeater keeps them all as its children. WinUI holds the pool where the
/// collector cannot see that an element leads back to it, so a page left while a card waited here stayed in memory for good.
/// </para>
/// </summary>
public sealed partial class ElementPool : IElementFactory
{
    // An element's place in _elements, on the element itself: a list of them here would hold every card.
    private static readonly DependencyProperty NumberProperty = DependencyProperty.RegisterAttached(
        "Number", typeof(int), typeof(ElementPool), new PropertyMetadata(-1));

    // Each template with the numbers of its elements that wait for an item, the longest waiting first.
    private readonly List<(DataTemplate Template, List<int> Free)> _kinds = [];
    // Each element made: its template, the item it shows or showed last, and the way back to it.
    private readonly List<(int Kind, object? Item, WeakReference<UIElement> Made)> _elements = [];

    /// <summary>Gets or sets the template of every item, where <see cref="ItemTemplateSelector"/> picks none.</summary>
    public DataTemplate? ItemTemplate { get; set; }

    /// <summary>Gets or sets what picks an item's template.</summary>
    public DataTemplateSelector? ItemTemplateSelector { get; set; }

    public UIElement GetElement(ElementFactoryGetArgs args)
    {
        object? item = args.Data;
        var template = ItemTemplateSelector?.SelectTemplate(item) ?? ItemTemplate
            ?? throw new InvalidOperationException("An ElementPool needs a template.");
        int kind = KindOf(template);
        var free = _kinds[kind].Free;
        while (free.Count > 0)
        {
            int at = Math.Max(0, free.FindIndex(number => ReferenceEquals(_elements[number].Item, item)));
            int number = free[at];
            free.RemoveAt(at);
            var way = _elements[number].Made;
            if (way.TryGetTarget(out var waiting))
            {
                _elements[number] = (kind, item, way);
                return waiting;
            }
        }
        var made = (UIElement)template.LoadContent();
        made.SetValue(NumberProperty, _elements.Count);
        _elements.Add((kind, item, new WeakReference<UIElement>(made)));
        return made;
    }

    // The element stays the repeater's child, out of sight, as WinUI's own pool leaves it.
    public void RecycleElement(ElementFactoryRecycleArgs args)
    {
        int number = (int)args.Element.GetValue(NumberProperty);
        _kinds[_elements[number].Kind].Free.Add(number);
    }

    private int KindOf(DataTemplate template)
    {
        int kind = _kinds.FindIndex(known => known.Template == template);
        if (kind < 0)
        {
            kind = _kinds.Count;
            _kinds.Add((template, []));
        }
        return kind;
    }
}
