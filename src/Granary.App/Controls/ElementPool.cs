using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls;

/// <summary>
/// Gives an <see cref="ItemsRepeater"/> its elements from a template, or from the one a selector picks, and keeps those it lets
/// go for its next ones: first for the same item, whose element then changes nothing, else the one let go longest ago. WinUI
/// does much the same for a template set on the repeater itself, but ties each element to the template, the template to a pool
/// and the pool to the repeater: every full collection then walked the whole list once for each card it met, half a second to a
/// second and a half after a library was scrolled. One pool belongs to one repeater.
/// </summary>
public sealed partial class ElementPool : IElementFactory
{
    // An element's place in _elements, on the element itself: a list of them here would hold every card.
    private static readonly DependencyProperty NumberProperty = DependencyProperty.RegisterAttached(
        "Number", typeof(int), typeof(ElementPool), new PropertyMetadata(-1));

    // Each template with the numbers of its elements that wait for an item, the longest waiting first.
    private readonly List<(DataTemplate Template, List<int> Free)> _kinds = [];
    // Each element made: its template, the item it shows or showed last, and the element itself while it waits.
    private readonly List<(int Kind, object? Item, UIElement? Waiting)> _elements = [];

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
        if (free.Count == 0)
        {
            var made = (UIElement)template.LoadContent();
            made.SetValue(NumberProperty, _elements.Count);
            _elements.Add((kind, item, null));
            return made;
        }
        int at = Math.Max(0, free.FindIndex(number => ReferenceEquals(_elements[number].Item, item)));
        int number = free[at];
        free.RemoveAt(at);
        var element = _elements[number].Waiting!;
        _elements[number] = (kind, item, null);
        return element;
    }

    // The element stays the repeater's child, out of sight, as WinUI's own pool leaves it.
    public void RecycleElement(ElementFactoryRecycleArgs args)
    {
        int number = (int)args.Element.GetValue(NumberProperty);
        var (kind, item, _) = _elements[number];
        _elements[number] = (kind, item, args.Element);
        _kinds[kind].Free.Add(number);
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
