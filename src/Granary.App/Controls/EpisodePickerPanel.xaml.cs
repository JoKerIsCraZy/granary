using Granary.Core.Texts;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Detail;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace Granary.App.Controls;

/// <summary>What was picked in the dialog, to be done once it is gone.</summary>
/// <param name="OpensEpisode">It puts an episode in the page's hero; otherwise it only moves the row.</param>
/// <param name="ByKeyboard">Picked with the keyboard or a remote, whichever way the dialog was opened.</param>
internal sealed record EpisodePick(bool OpensEpisode, bool ByKeyboard, Action Run);

/// <summary>The picker's dialog content; <see cref="ShowAsync"/> shows it and gives what the viewer picked.</summary>
public sealed partial class EpisodePickerPanel : UserControl
{
    private const int Columns = 4;

    private Action<EpisodePick>? _picked;

    public EpisodePickerPanel(EpisodePickerViewModel picker)
    {
        Picker = picker;
        InitializeComponent();
        foreach (var range in picker.Ranges)
        {
            AddRange(range);
        }
    }

    public EpisodePickerViewModel Picker { get; }

    public static Visibility HiddenBy(bool state) => state ? Visibility.Collapsed : Visibility.Visible;

    /// <param name="searches">Opens on the search field; otherwise on the shown range.</param>
    /// <returns>What was picked; null for a dialog closed without a pick.</returns>
    internal static async Task<EpisodePick?> ShowAsync(XamlRoot root, EpisodePickerViewModel picker, bool searches)
    {
        var panel = new EpisodePickerPanel(picker);
        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Title = AppText.Get("web.detail.episodes.heading"),
            Content = panel,
            CloseButtonText = AppText.Get("web.ui.close"),
            // Enter in the search opens what it found.
            DefaultButton = ContentDialogButton.None,
        };
        EpisodePick? pick = null;
        panel._picked = picked =>
        {
            pick = picked;
            dialog.Hide();
        };
        dialog.Opened += (_, _) => panel.TakeFocus(searches);
        try
        {
            await dialog.ShowLocalizedAsync();
        }
        catch (Exception ex)
        {
            // Another dialog may already be open; the page stays as it is then.
            App.Services.GetRequiredService<ILogger<EpisodePickerPanel>>().LogWarning("The episode picker could not be shown: {Error}", ex.GetType().Name);
        }
        return pick;
    }

    private void TakeFocus(bool searches)
    {
        if (!searches && Ranges.Children.OfType<Button>().FirstOrDefault(button => button.Tag is EpisodeRangeChoice { IsSelected: true }) is { } shown)
        {
            shown.Focus(FocusState.Programmatic);
        }
        else
        {
            Search.Focus(FocusState.Programmatic);
        }
    }

    private void AddRange(EpisodeRangeChoice range)
    {
        int place = Ranges.Children.Count;
        if (place % Columns == 0)
        {
            Ranges.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        }
        var label = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        label.Children.Add(new TextBlock { Text = range.Label });
        if (range.IsWatched)
        {
            label.Children.Add(new FontIcon { Glyph = "\uE73E", FontSize = 12 });
        }
        var button = new Button
        {
            Tag = range,
            Content = label,
            Style = (Style)Resources["RangeStyle"],
            Background = Brush(range.IsSelected ? "SiloPrimaryBrush" : "SiloSurfaceRaisedBrush"),
            Foreground = Brush(range.IsSelected ? "SiloOnPrimaryBrush" : "SiloForegroundBrush"),
        };
        AutomationProperties.SetName(button, range.AccessibleName);
        AutomationProperties.SetItemStatus(button, PlayerMenus.Status(range.IsSelected));
        button.Click += OnRangeClick;
        Grid.SetRow(button, place / Columns);
        Grid.SetColumn(button, place % Columns);
        Ranges.Children.Add(button);
    }

    private void OnRangeClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: EpisodeRangeChoice range })
        {
            _picked?.Invoke(new EpisodePick(false, IsByKeyboard(sender), () => Picker.ShowRange(range)));
        }
    }

    private void OnNextUpClick(object sender, RoutedEventArgs e) =>
        _picked?.Invoke(new EpisodePick(Picker.NextUpOpensEpisode, IsByKeyboard(sender), Picker.ShowNextUp));

    private void OnLatestClick(object sender, RoutedEventArgs e) => _picked?.Invoke(new EpisodePick(true, IsByKeyboard(sender), Picker.OpenLatest));

    private void OnMatchClick(object sender, RoutedEventArgs e) => Open((sender as FrameworkElement)?.DataContext as EpisodeMatch, IsByKeyboard(sender));

    private void OnSearchKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && Picker.First is { } first)
        {
            e.Handled = true;
            Open(first, byKeyboard: true);
        }
    }

    private static bool IsByKeyboard(object sender) => sender is Control { FocusState: FocusState.Keyboard };

    private void Open(EpisodeMatch? match, bool byKeyboard)
    {
        if (match is not null)
        {
            _picked?.Invoke(new EpisodePick(true, byKeyboard, () => Picker.Open(match)));
        }
    }

    private static Brush Brush(string key) => (Brush)Application.Current.Resources[key];
}
