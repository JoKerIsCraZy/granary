using Granary.Core.Texts;
using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls.LiveTv;

/// <summary>
/// The one thing a program's title is marked with, as the web's <c>ProgramBadge.tsx</c>: LIVE while a broadcast is on, else
/// PREMIERE or NEW. Without a mark it takes no room.
/// </summary>
public sealed partial class TvProgramBadge : UserControl
{
    public static readonly DependencyProperty MarkProperty =
        DependencyProperty.Register(nameof(Mark), typeof(TvProgramMark), typeof(TvProgramBadge),
            new PropertyMetadata(TvProgramMark.None, (sender, _) => ((TvProgramBadge)sender).Show()));

    private const double Ground = 0.1;
    private const double Edge = 0.3;

    private readonly TextBlock _text;
    private readonly Border _box;

    public TvProgramBadge()
    {
        _text = new TextBlock
        {
            FontSize = 10, LineHeight = 16, FontWeight = Microsoft.UI.Text.FontWeights.Bold, LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            FontFamily = (FontFamily)Application.Current.Resources["SiloFontBold"], TextWrapping = TextWrapping.NoWrap,
        };
        _box = new Border { Child = _text, Padding = new Thickness(4, 0, 4, 0), CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1) };
        Content = _box;
        IsTabStop = false;
        Visibility = Visibility.Collapsed;
    }

    public TvProgramMark Mark
    {
        get => (TvProgramMark)GetValue(MarkProperty);
        set => SetValue(MarkProperty, value);
    }

    /// <summary>Colors a mark's box and its text: red for live, blue for a premiere and a first airing.</summary>
    internal static void Paint(Border box, TextBlock text, bool isLive)
    {
        var brush = (SolidColorBrush)Application.Current.Resources[isLive ? "SiloDestructiveBrush" : "SiloInfoBrush"];
        text.Foreground = brush;
        box.Background = new SolidColorBrush(brush.Color) { Opacity = Ground };
        box.BorderBrush = new SolidColorBrush(brush.Color) { Opacity = Edge };
    }

    private void Show()
    {
        Visibility = Mark == TvProgramMark.None ? Visibility.Collapsed : Visibility.Visible;
        if (Mark == TvProgramMark.None)
        {
            return;
        }
        _text.Text = AppText.Upper(AppText.Get(Mark switch
        {
            TvProgramMark.Live => "web.tv.detail.live",
            TvProgramMark.Premiere => "web.tv.detail.premiere",
            _ => "web.tv.onNow.new",
        }));
        Paint(_box, _text, Mark == TvProgramMark.Live);
    }
}
