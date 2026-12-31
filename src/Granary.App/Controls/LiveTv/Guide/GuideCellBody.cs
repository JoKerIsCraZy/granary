using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Guide;
using Granary.Core.ViewModels.LiveTv;
using Granary.Core.ViewModels.LiveTv.Guide;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;

namespace Granary.App.Controls.LiveTv.Guide;

/// <summary>
/// The text in a cell of the guide (the web's <c>components/tv/GuideCellBody.tsx</c>). The guide has hundreds of cells, so it lays its
/// few parts out itself: what comes first on a line takes the room it needs, and what follows is cut short or left out.
/// </summary>
public sealed partial class GuideCellBody : Panel
{
    private const double Inset = 10;
    private const double SmallInset = 4;
    private const double LineGap = 2;
    private const double BadgeGap = 6;
    private const double CodeGap = 8;
    private const double MarkSize = 28;
    private const double MarkGap = 10;
    private const double SecondLine = 16;

    // What the text gives up while the info mark shows at the cell's end.
    private const double InfoRoom = 16;
    private const double CompactInfoRoom = 22;

    // The web's ch of the second line's 12 px letters.
    private const double LetterWidth = 6.7;

    // The cell cuts what lies outside it: a part that does not fit goes there.
    private static readonly Rect Away = new(-10000, 0, 0, 0);

    private readonly TextBlock _title;
    private readonly List<(UIElement Part, Rect Place)> _places = [];
    private TextBlock? _second;
    private TextBlock? _aside;
    private TvProgramBadge? _badge;
    private Border? _mark;
    private HudIcon? _markIcon;
    private GuideCellLines _lines = new("");
    private (bool IsCompact, bool HasInfo, int NameFloor) _form;

    public GuideCellBody()
    {
        _title = NewText(14, isStrong: true);
        Children.Add(_title);
    }

    internal void Show(GuideCellText text, GuideCellLines lines, bool isCompact, bool hasInfo)
    {
        _lines = lines;
        _form = (isCompact, hasInfo, text.NameFloor);
        bool isProgram = text.Kind == GuideCellKind.Program;
        _title.Text = lines.Title;
        (_title.FontSize, _title.LineHeight) = lines.IsSmall ? (12, 15) : (14, 18);
        _title.TextWrapping = lines.IsSmall && !isCompact ? TextWrapping.Wrap : TextWrapping.NoWrap;
        _title.MaxLines = lines.IsSmall && !isCompact ? 2 : 1;
        bool isQuiet = text.Kind == GuideCellKind.Unlisted;
        _title.FontFamily = Font(isQuiet ? "SiloFontRegular" : "SiloFontSemiBold");
        _title.FontWeight = isQuiet ? Microsoft.UI.Text.FontWeights.Normal : Microsoft.UI.Text.FontWeights.SemiBold;
        // In one line the episode follows the title: its number whole or not at all, its name cut short.
        bool hasEpisode = isCompact && isProgram && !lines.IsSmall && lines.Title.Length > 0;
        Write(ref _second, hasEpisode ? text.EpisodeCode : lines.Second);
        Write(ref _aside, !hasEpisode ? lines.Aside : text is { EpisodeCode.Length: > 0, EpisodeName.Length: > 0 } ? TvText.Separator + text.EpisodeName : text.EpisodeName);
        if (lines.Mark != TvProgramMark.None && _badge is null)
        {
            Children.Add(_badge = new TvProgramBadge());
        }
        if (_badge is not null)
        {
            _badge.Mark = lines.Mark;
        }
        if (lines.HasBlockMark && _mark is null)
        {
            _markIcon = new HudIcon { Shape = "Layers", Size = 16 };
            Children.Add(_mark = new Border { Width = MarkSize, Height = MarkSize, CornerRadius = new CornerRadius(6), Child = _markIcon });
        }
        if (_mark is not null)
        {
            _mark.Visibility = lines.HasBlockMark ? Visibility.Visible : Visibility.Collapsed;
        }
        InvalidateMeasure();
    }

    internal void Paint(Brush ink, Brush quiet, Brush mark, Brush markInk)
    {
        _title.Foreground = ink;
        _second?.Foreground = quiet;
        _aside?.Foreground = quiet;
        if (_mark is not null)
        {
            _mark.Background = mark;
            _markIcon!.Foreground = markInk;
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        _places.Clear();
        double width = double.IsFinite(availableSize.Width) ? availableSize.Width : 0;
        double height = double.IsFinite(availableSize.Height) ? availableSize.Height : 0;
        double left = _lines.IsSmall ? SmallInset : Inset;
        double room = Math.Max(0, width - (2 * left));
        if (_mark is not null && _lines.HasBlockMark)
        {
            _mark.Measure(new Size(MarkSize, MarkSize));
            _places.Add((_mark, new Rect(left, (height - MarkSize) / 2, MarkSize, MarkSize)));
            left += MarkSize + MarkGap;
            room = Math.Max(0, room - MarkSize - MarkGap);
        }
        if (_form is { IsCompact: true, HasInfo: true })
        {
            room = Math.Max(0, room - CompactInfoRoom);
        }
        double badge = 0;
        if (_badge is not null)
        {
            _badge.Measure(new Size(double.PositiveInfinity, height));
            badge = _lines.Mark == TvProgramMark.None ? 0 : _badge.DesiredSize.Width + BadgeGap;
        }
        _title.Measure(new Size(Math.Max(0, room - badge), double.PositiveInfinity));
        double title = Math.Min(_title.DesiredSize.Width, Math.Max(0, room - badge));
        double line = _title.DesiredSize.Height;
        bool hasSecondLine = !_form.IsCompact && _second is { Text.Length: > 0 };
        double top = (height - line - (hasSecondLine ? LineGap + SecondLine : 0)) / 2;
        _places.Add((_title, new Rect(left, top, title, line)));
        if (_badge is not null)
        {
            _places.Add((_badge, badge == 0 ? Away : new Rect(left + title + BadgeGap, top + ((line - _badge.DesiredSize.Height) / 2), badge - BadgeGap, _badge.DesiredSize.Height)));
        }
        if (_form.IsCompact)
        {
            PlaceEpisode(left + title + badge, room - title - badge, (height - SecondLine) / 2);
        }
        else
        {
            PlaceSecondLine(left, Math.Max(0, room - (_form.HasInfo ? InfoRoom : 0)), top + line + LineGap);
        }
        return new Size(0, 0);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var (part, place) in _places)
        {
            part.Arrange(place);
        }
        return finalSize;
    }

    // The title took what it needs first: its episode gets what is left.
    private void PlaceEpisode(double left, double room, double top)
    {
        double at = left + CodeGap;
        room -= CodeGap;
        if (_second is not null)
        {
            bool fits = _second.Text.Length > 0 && WidthOf(_second) <= room;
            _places.Add((_second, fits ? new Rect(at, top, WidthOf(_second), SecondLine) : Away));
            if (_second.Text.Length > 0 && !fits)
            {
                room = 0;
            }
            else if (fits)
            {
                at += WidthOf(_second);
                room -= WidthOf(_second);
            }
        }
        if (_aside is not null)
        {
            double least = (_form.NameFloor + (_second is { Text.Length: > 0 } ? 3 : 0)) * LetterWidth;
            bool fits = _aside.Text.Length > 0 && room > 0 && WidthOf(_aside) is var whole && (whole <= room || room >= least);
            _aside.Measure(new Size(Math.Max(0, room), SecondLine));
            _places.Add((_aside, fits ? new Rect(at, top, Math.Min(_aside.DesiredSize.Width, room), SecondLine) : Away));
        }
    }

    private void PlaceSecondLine(double left, double room, double top)
    {
        double aside = 0;
        if (_aside is not null)
        {
            aside = _aside.Text.Length == 0 ? 0 : WidthOf(_aside);
            if (_lines.IsAsideDropped && _second is not null && WidthOf(_second) + aside > room)
            {
                aside = 0;
            }
        }
        double second = 0;
        if (_second is not null)
        {
            _second.Measure(new Size(Math.Max(0, room - aside), SecondLine));
            second = Math.Min(_second.DesiredSize.Width, Math.Max(0, room - aside));
            _places.Add((_second, _second.Text.Length == 0 ? Away : new Rect(left, top, second, SecondLine)));
        }
        if (_aside is not null)
        {
            _places.Add((_aside, aside == 0 ? Away : new Rect(left + second, top, aside, SecondLine)));
        }
    }

    private static double WidthOf(TextBlock text)
    {
        text.Measure(new Size(double.PositiveInfinity, SecondLine));
        return Math.Ceiling(text.DesiredSize.Width);
    }

    private void Write(ref TextBlock? block, string text)
    {
        if (text.Length > 0 && block is null)
        {
            Children.Add(block = NewText(12, isStrong: false));
        }
        block?.Text = text;
    }

    private static TextBlock NewText(double size, bool isStrong)
    {
        var text = new TextBlock
        {
            FontSize = size, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap, LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            LineHeight = isStrong ? 18 : SecondLine, FontFamily = Font(isStrong ? "SiloFontSemiBold" : "SiloFontRegular"),
            FontWeight = isStrong ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
        };
        if (!isStrong)
        {
            // Figures of one width: the times of a column line up.
            Typography.SetNumeralAlignment(text, FontNumeralAlignment.Tabular);
        }
        return text;
    }

    private static FontFamily Font(string key) => (FontFamily)Application.Current.Resources[key];
}
