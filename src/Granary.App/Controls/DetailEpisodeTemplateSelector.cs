using Granary.Core.ViewModels.Detail;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls;

/// <summary>The card of an entry in a season's row: an episode's, one the library has no file for, or several of those as a stack.</summary>
public sealed partial class DetailEpisodeTemplateSelector : DataTemplateSelector
{
    public DataTemplate? Episode { get; set; }

    public DataTemplate? Placeholder { get; set; }

    public DataTemplate? Stack { get; set; }

    protected override DataTemplate? SelectTemplateCore(object item) => item switch
    {
        DetailEpisodePlaceholder => Placeholder,
        DetailMissingStack => Stack,
        _ => Episode,
    };

    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container) => SelectTemplateCore(item);
}
