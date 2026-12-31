using System.ComponentModel;
using System.Windows.Input;
using Granary.Core.Texts;
using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace Granary.App.Controls.LiveTv;

/// <summary>
/// A program's details over the page. The panel holds the focus while it is open, the arrow keys included, and gives it back
/// to what opened it.
/// </summary>
public sealed partial class ProgramSheet : UserControl
{
    public static readonly DependencyProperty DetailsProperty =
        DependencyProperty.Register(nameof(Details), typeof(ProgramDetailsViewModel), typeof(ProgramSheet),
            new PropertyMetadata(null, (sender, _) => ((ProgramSheet)sender).OnDetailsChanged()));

    // The details shown last stay while the panel is closed: its bindings need some.
    public static readonly DependencyProperty ShownProperty =
        DependencyProperty.Register(nameof(Shown), typeof(ProgramDetailsViewModel), typeof(ProgramSheet), new PropertyMetadata(null));

    public static readonly DependencyProperty CloseCommandProperty =
        DependencyProperty.Register(nameof(CloseCommand), typeof(ICommand), typeof(ProgramSheet), new PropertyMetadata(null));

    private const int AboutLines = 4;
    private const double ScrollStep = 80;

    private Control? _opener;

    public ProgramSheet()
    {
        InitializeComponent();
        OnNowDot.Loaded += (_, _) => SkeletonPulse.Start(OnNowDot);
    }

    /// <summary>The details to show; null closes the panel.</summary>
    public ProgramDetailsViewModel? Details
    {
        get => (ProgramDetailsViewModel?)GetValue(DetailsProperty);
        set => SetValue(DetailsProperty, value);
    }

    public ProgramDetailsViewModel? Shown
    {
        get => (ProgramDetailsViewModel?)GetValue(ShownProperty);
        private set => SetValue(ShownProperty, value);
    }

    public ICommand? CloseCommand
    {
        get => (ICommand?)GetValue(CloseCommandProperty);
        set => SetValue(CloseCommandProperty, value);
    }

    /// <summary>Where the focus goes when what opened the details is gone (a favorite turned off leaves its shelf).</summary>
    public event EventHandler? FocusLost;

    private void OnDetailsChanged()
    {
        if (Shown is { } old)
        {
            old.PropertyChanged -= OnShownChanged;
        }
        if (Details is not { } details)
        {
            Close();
            return;
        }
        bool wasOpen = Visibility == Visibility.Visible;
        Shown = details;
        details.PropertyChanged += OnShownChanged;
        ShowFacts();
        ShowCredits();
        CloseAbout();
        Scroller.ChangeView(null, 0, null, disableAnimation: true);
        if (!wasOpen)
        {
            Open();
        }
    }

    private void Open()
    {
        _opener = XamlRoot is { } root ? FocusManager.GetFocusedElement(root) as Control : null;
        var state = _opener?.FocusState == FocusState.Keyboard ? FocusState.Keyboard : FocusState.Programmatic;
        // In from the right edge: the first place without a transition, the second with it.
        var transition = Panel.TranslationTransition;
        Panel.TranslationTransition = null;
        Panel.Translation = new((float)Panel.Width, 0, 0);
        Visibility = Visibility.Visible;
        Panel.TranslationTransition = transition;
        DispatcherQueue.TryEnqueue(() =>
        {
            Panel.Translation = default;
            CloseButton.Focus(state);
        });
    }

    private void Close()
    {
        if (Visibility == Visibility.Collapsed)
        {
            return;
        }
        var focused = XamlRoot is { } root ? FocusManager.GetFocusedElement(root) as DependencyObject : null;
        bool hadFocus = focused is not null && Holds(focused);
        var state = (focused as Control)?.FocusState == FocusState.Keyboard ? FocusState.Keyboard : FocusState.Programmatic;
        Visibility = Visibility.Collapsed;
        var opener = _opener;
        _opener = null;
        // Only a focus the panel held goes back: a page that is left puts it where it belongs itself.
        if (hadFocus && !(opener is { IsLoaded: true } && opener.Focus(state)))
        {
            FocusLost?.Invoke(this, EventArgs.Empty);
        }
    }

    private bool Holds(DependencyObject element)
    {
        for (var at = element; at is not null; at = VisualTreeHelper.GetParent(at))
        {
            if (ReferenceEquals(at, this))
            {
                return true;
            }
        }
        return false;
    }

    private void OnShownChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ProgramDetailsViewModel.Facts):
                ShowFacts();
                break;
            case nameof(ProgramDetailsViewModel.Credits):
                ShowCredits();
                break;
            // Another program began: its text is closed again.
            case nameof(ProgramDetailsViewModel.About):
                CloseAbout();
                break;
        }
    }

    // The facts as chips: a kind with its color, "Live" red, a premiere and a first airing blue.
    private void ShowFacts()
    {
        Facts.Children.Clear();
        foreach (var fact in Shown?.Facts ?? [])
        {
            Facts.Children.Add(Chip(fact));
        }
        Facts.Visibility = Facts.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static Border Chip(TvFact fact)
    {
        var resources = Application.Current.Resources;
        var text = new TextBlock
        {
            Text = fact.Text, FontSize = 12, LineHeight = 16, FontFamily = (FontFamily)resources["SiloFontSemiBold"], FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            Foreground = (Brush)resources[fact.Style is TvFactStyle.Plain or TvFactStyle.Kind ? "SiloForegroundBrush" : "SiloMutedBrush"],
        };
        var chip = new Border
        {
            Child = text, Padding = new Thickness(6, 2, 6, 2), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1),
            BorderBrush = TvLook.Solid(TvLook.Border),
        };
        if (fact.Style is TvFactStyle.Live or TvFactStyle.New)
        {
            TvProgramBadge.Paint(chip, text, fact.Style == TvFactStyle.Live);
        }
        else if (fact.Style is TvFactStyle.Kind or TvFactStyle.Stars)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            row.Children.Add(fact.Style == TvFactStyle.Stars
                ? new FontIcon { Glyph = "\uE735", FontSize = 11, Foreground = (Brush)resources["SiloMutedBrush"] }
                : Swatch(fact.Color));
            chip.Child = null;
            row.Children.Add(text);
            chip.Child = row;
        }
        if (fact.Label != fact.Text)
        {
            AutomationProperties.SetName(text, fact.Label);
        }
        return chip;
    }

    /// <summary>The square that shows a program type's color beside its name.</summary>
    internal static Border Swatch(Granary.Core.LiveTv.TvChannelColor? color)
    {
        var swatch = new Border
        {
            Width = 10, Height = 10, CornerRadius = new CornerRadius(3), VerticalAlignment = VerticalAlignment.Center,
            Background = color is null ? (Brush)Application.Current.Resources["SiloMutedBrush"] : TvLook.Accent(color),
        };
        AutomationProperties.SetAccessibilityView(swatch, AccessibilityView.Raw);
        return swatch;
    }

    private void ShowCredits()
    {
        Credits.Children.Clear();
        Credits.RowDefinitions.Clear();
        SetCreditsOpen(false);
        foreach (var credit in Shown?.Credits ?? [])
        {
            int row = Credits.RowDefinitions.Count;
            Credits.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var role = new TextBlock { Text = credit.Role, FontSize = 14, LineHeight = 20, Foreground = (Brush)Application.Current.Resources["SiloMutedBrush"] };
            var names = new TextBlock
            {
                Text = credit.Names, FontSize = 14, LineHeight = 20, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.Resources["SiloForegroundBrush"],
            };
            Grid.SetRow(role, row);
            Grid.SetRow(names, row);
            Grid.SetColumn(names, 1);
            Credits.Children.Add(role);
            Credits.Children.Add(names);
        }
    }

    private void SetCreditsOpen(bool open)
    {
        Credits.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        CreditsArrow.Glyph = open ? "\uE70D" : "\uE76C";
    }

    private void CloseAbout()
    {
        About.MaxLines = AboutLines;
        ShowMore();
    }

    private void OnAboutTrimmedChanged(TextBlock sender, IsTextTrimmedChangedEventArgs args) => ShowMore();

    // "More" only where the four lines cut the text; open, the button closes it again.
    private void ShowMore()
    {
        bool open = About.MaxLines == 0;
        MoreButton.Visibility = open || About.IsTextTrimmed ? Visibility.Visible : Visibility.Collapsed;
        MoreButton.Content = AppText.Get(open ? "web.tv.detail.less" : "web.tv.detail.more");
    }

    private void OnMoreClick(object sender, RoutedEventArgs e)
    {
        bool opens = About.MaxLines > 0;
        About.MaxLines = opens ? 0 : AboutLines;
        // The button stays, and the focus on it: the text is measured anew only later.
        MoreButton.Content = AppText.Get(opens ? "web.tv.detail.less" : "web.tv.detail.more");
    }

    private void OnCreditsClick(object sender, RoutedEventArgs e) => SetCreditsOpen(Credits.Visibility == Visibility.Collapsed);

    private void OnCloseClick(object sender, RoutedEventArgs e) => CloseCommand?.Execute(null);

    // Taps on the panel are its own: only the page beside it closes it.
    private void OnScrimTapped(object sender, TappedRoutedEventArgs e)
    {
        if (ReferenceEquals(e.OriginalSource, Scrim))
        {
            CloseCommand?.Execute(null);
        }
    }

    // The arrow keys stay in the panel; where nothing takes the focus that way, up and down scroll its text.
    private void OnPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        FocusNavigationDirection? direction = e.Key switch
        {
            VirtualKey.Up => FocusNavigationDirection.Up,
            VirtualKey.Down => FocusNavigationDirection.Down,
            VirtualKey.Left => FocusNavigationDirection.Left,
            VirtualKey.Right => FocusNavigationDirection.Right,
            _ => null,
        };
        if (direction is not { } towards)
        {
            return;
        }
        e.Handled = true;
        if (!FocusManager.TryMoveFocus(towards, new FindNextElementOptions { SearchRoot = Panel }) && towards is FocusNavigationDirection.Up or FocusNavigationDirection.Down)
        {
            Scroller.ChangeView(null, Scroller.VerticalOffset + (towards == FocusNavigationDirection.Up ? -ScrollStep : ScrollStep), null);
        }
    }

    public string Upper(string key) => AppText.Upper(AppText.Get(key));

    public double Position(int percent) => percent / 100.0;

    public string Star(bool isFavorite) => OnNowMenu.StarGlyph(isFavorite);

    public Brush StarBrush(bool isFavorite) => (Brush)Application.Current.Resources[isFavorite ? "SiloWarningBrush" : "SiloMutedBrush"];

    public Brush WatchFill(bool isOn) => isOn ? (Brush)Application.Current.Resources["SiloPrimaryBrush"] : TvLook.Solid(TvLook.Secondary);

    public Brush WatchInk(bool isOn) => (Brush)Application.Current.Resources[isOn ? "SiloOnPrimaryBrush" : "SiloForegroundBrush"];

    public Brush Accent(TvChannelLook channel) => TvLook.Accent(channel.Color);
}
