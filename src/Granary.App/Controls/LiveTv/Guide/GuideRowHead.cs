using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Guide;
using Granary.Core.Texts;
using Granary.Core.ViewModels.LiveTv;
using Granary.Core.ViewModels.LiveTv.Guide;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls.LiveTv.Guide;

/// <summary>
/// A channel at the start of its row of the guide: its number, its logo and its name, which watch it, and its star (the row header of
/// the web's <c>components/tv/GuideRow.tsx</c>).
/// </summary>
public sealed partial class GuideRowHead : UserControl
{
    // Five figures wide and set to the right, so the logos and names start on one line down the grid.
    private const double NumberWidth = 44;
    private const double Star = 36;
    private const double Unplayable = 0.5;

    private readonly Border _frame;
    private readonly Button _watch;
    private readonly Button _star;
    private readonly FontIcon _starIcon;
    private readonly TextBlock _number;
    private readonly TvChannelBadge _badge;
    private readonly TextBlock _name;
    private readonly TextBlock _note;
    private readonly HudIcon _noteIcon;
    private (GuideRow Row, double Height, bool IsCompact, bool IsNumbered, TextLanguage Language)? _shown;

    public GuideRowHead()
    {
        var resources = Application.Current.Resources;
        var style = (Style)resources["SiloTvButtonStyle"];
        var semiBold = (FontFamily)resources["SiloFontSemiBold"];
        _number = new TextBlock
        {
            FontSize = 14, FontFamily = (FontFamily)resources["SiloFontBold"], FontWeight = Microsoft.UI.Text.FontWeights.Bold, MinWidth = NumberWidth,
            TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0),
            Foreground = (Brush)resources["SiloForegroundBrush"],
        };
        _badge = new TvChannelBadge { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        _name = new TextBlock
        {
            FontSize = 14, LineHeight = 18, FontFamily = semiBold, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _note = new TextBlock
        {
            FontSize = 11, LineHeight = 14, FontFamily = (FontFamily)resources["SiloFontMedium"], FontWeight = Microsoft.UI.Text.FontWeights.Medium,
            TextTrimming = TextTrimming.CharacterEllipsis, Foreground = (Brush)resources["SiloMutedBrush"],
        };
        _noteIcon = new HudIcon { Shape = "CircleOff", Size = 14, Foreground = (Brush)resources["SiloMutedBrush"], VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };

        var names = new Grid { VerticalAlignment = VerticalAlignment.Center };
        names.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        names.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        names.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        names.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetColumn(_noteIcon, 1);
        Grid.SetRow(_note, 1);
        names.Children.Add(_name);
        names.Children.Add(_noteIcon);
        names.Children.Add(_note);
        var content = new Grid();
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(_badge, 1);
        Grid.SetColumn(names, 2);
        content.Children.Add(_number);
        content.Children.Add(_badge);
        content.Children.Add(names);

        _watch = NewButton(style, content);
        _watch.Padding = new Thickness(6, 0, 6, 0);
        _watch.HorizontalAlignment = HorizontalAlignment.Stretch;
        _watch.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        _watch.Click += (_, _) => Watched?.Invoke(this, EventArgs.Empty);
        _watch.PointerEntered += (_, _) => ToolTipService.SetToolTip(_watch, IsNameCut ? _name.Text : null);
        _starIcon = new FontIcon { FontSize = 16 };
        _star = NewButton(style, _starIcon);
        _star.Width = _star.Height = Star;
        _star.Click += (_, _) => FavoriteTurned?.Invoke(this, EventArgs.Empty);

        var row = new Grid { Padding = new Thickness(6, 0, 4, 0), ColumnSpacing = 4 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_star, 1);
        row.Children.Add(_watch);
        row.Children.Add(_star);
        _frame = new Border { BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = GuideGridView.RowLine, Child = row };
        Content = _frame;
        IsTabStop = false;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
    }

    public event EventHandler? Watched;

    public event EventHandler? FavoriteTurned;

    /// <summary>The row of the list it stands at.</summary>
    internal int Index { get; set; }

    internal string ChannelId => _shown?.Row.Channel.Id ?? "";

    /// <summary>The channel's number and whole name.</summary>
    internal string Label { get; private set; } = "";

    /// <summary>The name does not fit its lines.</summary>
    internal bool IsNameCut => _name.IsTextTrimmed;

    internal void Show(GuideRow row, TvChannelLook channel, double height, bool isCompact, bool isNumbered)
    {
        var shown = (row, height, isCompact, isNumbered, AppText.Language);
        if (_shown is { } old && ReferenceEquals(old.Row, row) && old == shown)
        {
            return;
        }
        _shown = shown;
        Label = channel.Label;
        _frame.Height = height;
        _watch.Height = height - (2 * GuideGridView.InsetOf(height));
        _number.Text = channel.Number;
        _number.Visibility = isNumbered ? Visibility.Visible : Visibility.Collapsed;
        _badge.Channel = channel;
        _badge.Size = isCompact ? 28 : 36;
        _badge.Opacity = channel.IsUnplayable ? Unplayable : 1;
        _name.Text = channel.Name;
        bool isOneLine = isCompact || channel.IsUnplayable;
        _name.TextWrapping = isOneLine ? TextWrapping.NoWrap : TextWrapping.Wrap;
        _name.MaxLines = isOneLine ? 1 : 2;
        _name.Foreground = (Brush)Application.Current.Resources[channel.IsUnplayable ? "SiloMutedBrush" : "SiloForegroundBrush"];
        string unplayable = channel.IsUnplayable ? AppText.Get("web.tv.live.unplayable") : "";
        _note.Text = unplayable;
        _note.Visibility = channel.IsUnplayable && !isCompact ? Visibility.Visible : Visibility.Collapsed;
        _noteIcon.Visibility = channel.IsUnplayable && isCompact ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(_watch, AppText.Get("web.tv.channel.watch", ("channel", channel.Label)) + (channel.IsUnplayable ? TvText.Separator + unplayable : ""));

        bool isFavorite = row.Channel.Favorite;
        string favorite = AppText.Get(isFavorite ? "web.tv.channel.removeFavorite" : "web.tv.channel.addFavorite", ("channel", channel.Label));
        _starIcon.Glyph = OnNowMenu.StarGlyph(isFavorite);
        _starIcon.Foreground = (Brush)Application.Current.Resources[isFavorite ? "SiloWarningBrush" : "SiloMutedBrush"];
        AutomationProperties.SetName(_star, favorite);
        ToolTipService.SetToolTip(_star, favorite);
    }

    /// <summary>The one of its two buttons that Tab comes to, if any.</summary>
    internal void SetTabStop(GuidePart? part)
    {
        _watch.IsTabStop = part == GuidePart.Channel;
        _star.IsTabStop = part == GuidePart.Favorite;
    }

    internal Control Part(GuidePart part) => part == GuidePart.Favorite ? _star : _watch;

    internal GuidePart PartOf(object? element) => ReferenceEquals(element, _star) ? GuidePart.Favorite : GuidePart.Channel;

    private static Button NewButton(Style style, UIElement content)
    {
        var button = new Button
        {
            Style = style, Content = content, IsTabStop = false, VerticalAlignment = VerticalAlignment.Center, ManipulationMode = ManipulationModes.None,
        };
        Pill.SetIsEnabled(button, false);
        button.CornerRadius = new CornerRadius(8);
        return button;
    }
}
