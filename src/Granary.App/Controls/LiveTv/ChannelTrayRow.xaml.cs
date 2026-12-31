using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Controls.LiveTv;

/// <summary>What a row of the player's channel list shows.</summary>
public sealed partial class ChannelTrayRow : UserControl
{
    public static readonly DependencyProperty RowProperty = DependencyProperty.Register(nameof(Row), typeof(ChannelRowViewModel),
        typeof(ChannelTrayRow), new PropertyMetadata(null));

    // The web's ch of the number's 18 px semibold: as wide as its zero.
    private const double FigureWidth = 12.9;

    // A row of a list narrower than the web's 24rem, less the list's own edges.
    private const double RoomyFrom = 360;

    private const double UnplayableBadge = 0.5;

    public ChannelTrayRow() => InitializeComponent();

    public ChannelRowViewModel? Row
    {
        get => (ChannelRowViewModel?)GetValue(RowProperty);
        set => SetValue(RowProperty, value);
    }

    // By the width it is measured at (AGENTS.md, "Items of an ItemsRepeater").
    protected override Size MeasureOverride(Size availableSize)
    {
        if (double.IsFinite(availableSize.Width) && availableSize.Width > 0)
        {
            bool isRoomy = availableSize.Width >= RoomyFrom;
            Columns.ColumnSpacing = isRoomy ? 12 : 8;
            Columns.Padding = isRoomy ? new Thickness(12, 0, 12, 0) : new Thickness(8, 0, 8, 0);
            Badge.Resize(isRoomy ? 44 : 32, 8, 11);
        }
        return base.MeasureOverride(availableSize);
    }

    // The functions the markup binds are instance methods, as x:Bind calls them on the control.
    public GridLength NumberWidth(int characters) => new(Math.Ceiling(characters * FigureWidth));

    public double BadgeOpacity(bool isUnplayable) => isUnplayable ? UnplayableBadge : 1;

    public Brush NumberBrush(bool isCurrent) => Resource(isCurrent ? "SiloHudPaperBrush" : "SiloHudAshBrush");

    public Brush HeadingBrush(bool isUnplayable) => Resource(isUnplayable ? "SiloHudAshBrush" : "SiloHudPaperBrush");

    public Brush Accent(TvChannelLook channel) => channel.Color is null ? Resource("SiloHudLampBrush") : TvLook.Accent(channel.Color);

    private static Brush Resource(string key) => (Brush)Application.Current.Resources[key];
}
