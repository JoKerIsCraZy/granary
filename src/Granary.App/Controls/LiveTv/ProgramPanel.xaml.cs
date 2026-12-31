using System.ComponentModel;
using System.Windows.Input;
using Granary.Core.Texts;
using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls.LiveTv;

/// <summary>The details of one program: in the sheet over the page, in the guide's panel, and in the card under the mouse.</summary>
public sealed partial class ProgramPanel : UserControl
{
    public static readonly DependencyProperty DetailsProperty =
        DependencyProperty.Register(nameof(Details), typeof(ProgramPanelViewModel), typeof(ProgramPanel),
            new PropertyMetadata(null, (sender, _) => ((ProgramPanel)sender).OnDetailsChanged()));

    // The details shown last stay while there are none: the bindings need some, and a sheet shows them while it closes.
    public static readonly DependencyProperty ShownProperty =
        DependencyProperty.Register(nameof(Shown), typeof(ProgramPanelViewModel), typeof(ProgramPanel), new PropertyMetadata(null));

    public static readonly DependencyProperty CloseCommandProperty =
        DependencyProperty.Register(nameof(CloseCommand), typeof(ICommand), typeof(ProgramPanel), new PropertyMetadata(null));

    public static readonly DependencyProperty CloseTextProperty =
        DependencyProperty.Register(nameof(CloseText), typeof(string), typeof(ProgramPanel), new PropertyMetadata(""));

    private const int AboutLines = 4;
    private const double CardPicture = 176;

    private bool _isCard;

    public ProgramPanel()
    {
        InitializeComponent();
        CloseText = AppText.Get("web.ui.close");
        OnNowDot.Loaded += (_, _) => SkeletonPulse.Start(OnNowDot);
    }

    /// <summary>The details to show; null keeps the ones shown last, which no longer change.</summary>
    public ProgramPanelViewModel? Details
    {
        get => (ProgramPanelViewModel?)GetValue(DetailsProperty);
        set => SetValue(DetailsProperty, value);
    }

    public ProgramPanelViewModel? Shown
    {
        get => (ProgramPanelViewModel?)GetValue(ShownProperty);
        private set => SetValue(ShownProperty, value);
    }

    /// <summary>What the ✕ over the picture does.</summary>
    public ICommand? CloseCommand
    {
        get => (ICommand?)GetValue(CloseCommandProperty);
        set => SetValue(CloseCommandProperty, value);
    }

    /// <summary>The ✕'s name.</summary>
    public string CloseText
    {
        get => (string)GetValue(CloseTextProperty);
        set => SetValue(CloseTextProperty, value);
    }

    /// <summary>Said under everything else; empty for nothing.</summary>
    public string Hint
    {
        get => FooterText.Text;
        set
        {
            FooterText.Text = value;
            FooterBox.Visibility = value.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    /// <summary>The picture beside the title instead of over it, and no ✕: the card under the mouse goes by itself.</summary>
    public bool IsCard
    {
        get => _isCard;
        set
        {
            if (value == _isCard)
            {
                return;
            }
            _isCard = value;
            (value ? Top : Beside).Children.Remove(Picture);
            (value ? Beside : Top).Children.Insert(0, Picture);
            Top.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
            (Picture.Width, Picture.CornerRadius) = value ? (CardPicture, new CornerRadius(8)) : (double.NaN, default);
            Picture.VerticalAlignment = value ? VerticalAlignment.Top : VerticalAlignment.Stretch;
            Beside.Margin = new Thickness(0, 0, value ? 16 : 0, 0);
            (Body.Padding, Body.Spacing, Header.Spacing) = value ? (new Thickness(16), 12, 8) : (new Thickness(20), 14, 14);
        }
    }

    internal bool FocusClose(FocusState state) => CloseButton.Focus(state);

    private void OnDetailsChanged()
    {
        if (Shown is { } old)
        {
            old.PropertyChanged -= OnShownChanged;
        }
        if (Details is not { } details)
        {
            return;
        }
        Shown = details;
        details.PropertyChanged += OnShownChanged;
        ShowFacts();
        ShowCredits();
        CloseAbout();
    }

    private void OnShownChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ProgramPanelViewModel.Facts):
                ShowFacts();
                break;
            case nameof(ProgramPanelViewModel.Credits):
                ShowCredits();
                break;
            // Another program: its text is closed again.
            case nameof(ProgramPanelViewModel.About):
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

    public string Upper(string key) => AppText.Upper(AppText.Get(key));

    public double Position(int percent) => percent / 100.0;

    public string Star(bool isFavorite) => OnNowMenu.StarGlyph(isFavorite);

    public Brush StarBrush(bool isFavorite) => (Brush)Application.Current.Resources[isFavorite ? "SiloWarningBrush" : "SiloMutedBrush"];

    public Brush WatchFill(bool isOn) => isOn ? (Brush)Application.Current.Resources["SiloPrimaryBrush"] : TvLook.Solid(TvLook.Secondary);

    public Brush WatchInk(bool isOn) => (Brush)Application.Current.Resources[isOn ? "SiloOnPrimaryBrush" : "SiloForegroundBrush"];

    public Brush Accent(TvChannelLook channel) => TvLook.Accent(channel.Color);

    public Brush AboutInk(string note) => note.Length > 0 ? (Brush)Application.Current.Resources["SiloMutedBrush"] : TvLook.SecondaryInk;

    // The web mixes the channel's accent into the border, and its tile into the ground; without a color it takes the muted grey.
    public Brush RunBorder(TvChannelLook channel) => TvLook.Solid(TvLook.Mix(AccentOf(channel), 0.35, TvLook.Border));

    public Brush RunGround(TvChannelLook channel) =>
        TvLook.Solid(TvLook.WithAlpha(channel.Color is { } color ? TvLook.FromHex(color.Tile) : TvLook.MutedInk, 0.1));

    private static Windows.UI.Color AccentOf(TvChannelLook channel) => channel.Color is { } color ? TvLook.FromHex(color.Accent) : TvLook.MutedInk;
}
