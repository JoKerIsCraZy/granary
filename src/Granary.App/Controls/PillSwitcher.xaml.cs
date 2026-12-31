using Granary.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls;

/// <summary>A pill per option of <see cref="ItemsSource"/>; <see cref="SelectedItem"/> is the one chosen, both ways.</summary>
public sealed partial class PillSwitcher : UserControl
{
    public static readonly DependencyProperty ItemsSourceProperty = DependencyProperty.Register(nameof(ItemsSource),
        typeof(IReadOnlyList<PillOption>), typeof(PillSwitcher), new PropertyMetadata(null, (sender, _) => ((PillSwitcher)sender).Build()));

    public static readonly DependencyProperty SelectedItemProperty = DependencyProperty.Register(nameof(SelectedItem),
        typeof(PillOption), typeof(PillSwitcher), new PropertyMetadata(null, (sender, _) => ((PillSwitcher)sender).Check()));

    // On an outlined pill the count is a step quieter than its label; on the accent only the label's own colour is sure to read.
    private const double QuietCount = 0.81;

    private readonly string _group = Guid.NewGuid().ToString("N");
    private bool _checking;

    public PillSwitcher() => InitializeComponent();

    public IReadOnlyList<PillOption>? ItemsSource
    {
        get => (IReadOnlyList<PillOption>?)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public PillOption? SelectedItem
    {
        get => (PillOption?)GetValue(SelectedItemProperty);
        set => SetValue(SelectedItemProperty, value);
    }

    private void Build()
    {
        Pills.Children.Clear();
        foreach (var option in ItemsSource ?? [])
        {
            if (option.IsSeparated)
            {
                Pills.Children.Add(new Border
                {
                    Width = 1,
                    Height = 20,
                    Margin = new Thickness(6, 0, 6, 0),
                    Background = (Brush)Application.Current.Resources["SiloBorderBrush"],
                });
            }
            Pills.Children.Add(PillOf(option));
        }
        Check();
    }

    private RadioButton PillOf(PillOption option)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        content.Children.Add(new TextBlock { Text = option.Label, VerticalAlignment = VerticalAlignment.Center });
        if (option.Count is not null)
        {
            content.Children.Add(new TextBlock
            {
                Text = option.CountText,
                FontSize = 12.5,
                FontFamily = (FontFamily)Application.Current.Resources["SiloFontRegular"],
                FontWeight = Microsoft.UI.Text.FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center,
            });
        }
        var pill = new RadioButton { Content = content, Tag = option, GroupName = _group, Style = (Style)Resources["SwitcherPillStyle"] };
        AutomationProperties.SetName(pill, option.Name);
        pill.Checked += (_, _) =>
        {
            if (!_checking)
            {
                SelectedItem = option;
            }
        };
        return pill;
    }

    private void Check()
    {
        _checking = true;
        try
        {
            foreach (var pill in Pills.Children.OfType<RadioButton>())
            {
                bool chosen = Equals(pill.Tag, SelectedItem);
                pill.IsChecked = chosen;
                if (pill.Content is StackPanel { Children: [_, TextBlock count] })
                {
                    count.Opacity = chosen ? 1 : QuietCount;
                }
            }
        }
        finally
        {
            _checking = false;
        }
    }
}
