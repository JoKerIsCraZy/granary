using System.Windows.Input;
using Granary.Core.Navigation;
using Granary.Core.Texts;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Detail;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls;

/// <summary>The hero of <see cref="Views.ItemDetailPage"/>; it shows and acts on <see cref="ViewModel"/>.</summary>
public sealed partial class DetailHero : UserControl
{
    public static readonly DependencyProperty ViewModelProperty =
        DependencyProperty.Register(nameof(ViewModel), typeof(ItemDetailViewModel), typeof(DetailHero), new PropertyMetadata(null));

    public static readonly DependencyProperty BackTextProperty =
        DependencyProperty.Register(nameof(BackText), typeof(string), typeof(DetailHero), new PropertyMetadata(""));

    public static readonly DependencyProperty BackCommandProperty =
        DependencyProperty.Register(nameof(BackCommand), typeof(ICommand), typeof(DetailHero), new PropertyMetadata(null));

    public static readonly DependencyProperty PageHeightProperty =
        DependencyProperty.Register(nameof(PageHeight), typeof(double), typeof(DetailHero), new PropertyMetadata(0d));

    public DetailHero() => InitializeComponent();

    /// <summary>Play, where keyboard focus starts when the page opens with a remote, as on Silo's TV app.</summary>
    public Control ArrivalFocus => Actions.Play;

    public ItemDetailViewModel? ViewModel
    {
        get => (ItemDetailViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    /// <summary>"← Back to Dark" over an episode; empty for none.</summary>
    public string BackText
    {
        get => (string)GetValue(BackTextProperty);
        set => SetValue(BackTextProperty, value);
    }

    /// <summary>Shows the series in the episode's place.</summary>
    public ICommand? BackCommand
    {
        get => (ICommand?)GetValue(BackCommandProperty);
        set => SetValue(BackCommandProperty, value);
    }

    /// <summary>How high the page shows, which the hero fills a part of (<see cref="DetailHeroLayout"/>).</summary>
    public double PageHeight
    {
        get => (double)GetValue(PageHeightProperty);
        set => SetValue(PageHeightProperty, value);
    }

    // Static helpers because x:Bind function bindings call them; TitlePage shares them.
    public static double LeastHeight(double pageHeight, bool isOfSeries) => DetailHeroLayout.MinHeight(pageHeight, isOfSeries);

    public static ImageSource? LoadImage(Uri? url, int decodeWidth) => Artwork.Load(url, decodeWidth);

    public static Visibility Shows(string? text) => string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;

    public static Visibility Not(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    public static Visibility Either(bool first, bool second) => first || second ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility Both(bool first, bool second) => first && second ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility ShowsUnless(bool shown, bool hidden) => shown && !hidden ? Visibility.Visible : Visibility.Collapsed;

    // The More button shows for any of its groups: the library's, Watch Party, Report an issue.
    public static Visibility Any(bool first, bool second, bool third) => first || second || third ? Visibility.Visible : Visibility.Collapsed;

    // The line before Report an issue, when a group comes before it.
    public static Visibility AfterAny(bool shown, bool first, bool second) => shown && (first || second) ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility ShowsPoster(bool hasPoster, bool isOfSeries, bool isNarrow) =>
        hasPoster && !(isOfSeries && isNarrow) ? Visibility.Visible : Visibility.Collapsed;

    // A series' own logo, or a season's; an episode's has a place and size of its own.
    public static Visibility ShowsSeriesLogo(bool showsLogo, bool isOfSeries, bool isEpisode) =>
        showsLogo && isOfSeries && !isEpisode ? Visibility.Visible : Visibility.Collapsed;

    public static Brush ActiveForeground(bool isActive) => Resource(isActive ? "SiloPrimaryBrush" : "SiloForegroundBrush");

    // A favourite's heart stays red whatever the accent: the web's text-red-400 (ItemDetail/components/ActionBar.tsx).
    public static Brush FavoriteForeground(bool isFavorite) => Resource(isFavorite ? "SiloFavoriteLightBrush" : "SiloForegroundBrush");

    // Segoe Fluent Icons: Heart, HeartFill; Add, Accept.
    public static string HeartGlyph(bool isFavorite) => isFavorite ? "" : "";

    public static string WatchlistGlyph(bool inWatchlist) => inWatchlist ? "" : "";

    // The pickers' chips, in the web's words and in capitals as its CSS shows them.
    public static string DefaultChip => AppText.Upper(AppText.Get("web.detail.mediaInfo.defaultBadge"));

    public static string ForcedChip => AppText.Upper(AppText.Get("web.detail.mediaInfo.forced"));

    public static string HearingImpairedChip => AppText.Get("web.detail.mediaInfo.hearingImpairedShort");

    private static Brush Resource(string key) => (Brush)Application.Current.Resources[key];

    // A missing or expired logo: the display title takes its place.
    private void OnLogoFailed(object sender, ExceptionRoutedEventArgs e) => ViewModel?.OnLogoFailed();

    // The button goes with the episode it leaves: keyboard focus stays in the hero, on the series' Play.
    private void OnBackClick(object sender, RoutedEventArgs e)
    {
        if (BackToSeries.FocusState == FocusState.Keyboard)
        {
            DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () => Actions.Play.Focus(FocusState.Keyboard));
        }
    }

    private void OnActionErrorClosed(InfoBar sender, object args) => ViewModel?.DismissActionError();

    // The link goes with what it hid: keyboard focus moves on to Play, the next stop, rather than to nowhere.
    private void OnRevealOverviewClick(object sender, RoutedEventArgs e)
    {
        bool byKeyboard = RevealOverviewButton.FocusState is FocusState.Keyboard or FocusState.Programmatic;
        ViewModel?.RevealOverviewCommand.Execute(null);
        if (byKeyboard)
        {
            Actions.Play.Focus(FocusState.Keyboard);
        }
    }

    // A picker's menu takes its rows as it opens and keeps them while it is open: the page reads the item again after a
    // save, and new rows under an open menu would take the focus out of it. It opens on the chosen row, so the arrows
    // start from there.
    private void OnVersionMenuOpening(object? sender, object e) => VersionRows.ItemsSource = ViewModel?.Pickers.Versions;

    private void OnAudioMenuOpening(object? sender, object e) => AudioRows.ItemsSource = ViewModel?.Pickers.Audio;

    private void OnSubtitleMenuOpening(object? sender, object e) => SubtitleRows.ItemsSource = ViewModel?.Pickers.Subtitles;

    private void OnVersionMenuOpened(object? sender, object e) =>
        FocusRow(VersionRows, (VersionRows.ItemsSource as IReadOnlyList<DetailVersionOption>)?.ToList().FindIndex(option => option.IsSelected) ?? -1);

    private void OnAudioMenuOpened(object? sender, object e) =>
        FocusRow(AudioRows, (AudioRows.ItemsSource as IReadOnlyList<DetailAudioOption>)?.ToList().FindIndex(option => option.IsSelected) ?? -1);

    private void OnSubtitleMenuOpened(object? sender, object e) =>
        FocusRow(SubtitleRows, (SubtitleRows.ItemsSource as IReadOnlyList<DetailSubtitleOption>)?.ToList().FindIndex(option => option.IsSelected) ?? -1);

    private void OnVersionClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: DetailVersionOption option })
        {
            VersionMenu.Hide();
            ViewModel?.SelectVersionCommand.Execute(option);
        }
    }

    private void OnAudioClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: DetailAudioOption option })
        {
            AudioMenu.Hide();
            ViewModel?.SelectAudioCommand.Execute(option);
        }
    }

    private void OnSubtitleClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: DetailSubtitleOption option })
        {
            SubtitleMenu.Hide();
            ViewModel?.SelectSubtitleCommand.Execute(option);
        }
    }

    private static void FocusRow(ItemsControl rows, int index)
    {
        // The rows were handed over as the menu opened: lay them out before looking for one.
        rows.UpdateLayout();
        if (index >= 0 && rows.ContainerFromIndex(index) is DependencyObject row && FirstButton(row) is { } button)
        {
            button.Focus(FocusState.Programmatic);
        }
    }

    // The row's button: the template's root, or under a subtitle section's heading.
    private static Button? FirstButton(DependencyObject element)
    {
        if (element is Button button)
        {
            return button;
        }
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
        {
            if (FirstButton(VisualTreeHelper.GetChild(element, i)) is { } found)
            {
                return found;
            }
        }
        return null;
    }
}
