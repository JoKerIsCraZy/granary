using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls.LiveTv;

/// <summary>A shelf's name with how many channels it holds beside it, on one baseline (the web's <c>ShelfTitle</c>).</summary>
public sealed partial class OnNowShelfTitle : Grid
{
    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(OnNowShelfTitle),
            new PropertyMetadata("", (sender, e) => ((OnNowShelfTitle)sender)._title.Text = (string?)e.NewValue ?? ""));

    public static readonly DependencyProperty CountProperty =
        DependencyProperty.Register(nameof(Count), typeof(string), typeof(OnNowShelfTitle),
            new PropertyMetadata("", (sender, e) => ((OnNowShelfTitle)sender)._count.Text = (string?)e.NewValue ?? ""));

    private readonly TextBlock _title;
    private readonly TextBlock _count;

    public OnNowShelfTitle()
    {
        ColumnSpacing = 8;
        HorizontalAlignment = HorizontalAlignment.Left;
        ColumnDefinitions.Add(new ColumnDefinition());
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _title = new TextBlock
        {
            FontSize = 18, LineHeight = 28, TextTrimming = TextTrimming.CharacterEllipsis, CharacterSpacing = -25, VerticalAlignment = VerticalAlignment.Bottom,
            FontFamily = (FontFamily)Application.Current.Resources["SiloFontBold"], FontWeight = Microsoft.UI.Text.FontWeights.Bold,
            Foreground = (Brush)Application.Current.Resources["SiloForegroundBrush"],
        };
        AutomationProperties.SetHeadingLevel(_title, AutomationHeadingLevel.Level2);
        _count = new TextBlock
        {
            FontSize = 14, LineHeight = 24, VerticalAlignment = VerticalAlignment.Bottom,
            FontFamily = (FontFamily)Application.Current.Resources["SiloFontMedium"], FontWeight = Microsoft.UI.Text.FontWeights.Medium,
            Foreground = (Brush)Application.Current.Resources["SiloMutedBrush"],
        };
        SetColumn(_count, 1);
        Children.Add(_title);
        Children.Add(_count);
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Count
    {
        get => (string)GetValue(CountProperty);
        set => SetValue(CountProperty, value);
    }
}
