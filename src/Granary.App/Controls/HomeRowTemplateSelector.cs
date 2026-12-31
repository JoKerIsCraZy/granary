using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls;

/// <summary>A row of Home: cards of titles, or what Live TV has on now.</summary>
public sealed partial class HomeRowTemplateSelector : DataTemplateSelector
{
    public DataTemplate? Titles { get; set; }

    public DataTemplate? OnNow { get; set; }

    protected override DataTemplate? SelectTemplateCore(object item) => item is HomeOnNowRowViewModel ? OnNow : Titles;

    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container) => SelectTemplateCore(item);
}
