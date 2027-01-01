using Granary.Core.Overlays;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace Granary.App.Controls;

/// <summary>The artwork a card's badges stand on, in the card's pixels.</summary>
/// <param name="Scale">The artwork's width over the web's 185 px poster; 1 on a wide card.</param>
/// <param name="PixelScale">The screen's pixels in one of the card's.</param>
/// <param name="Status">What the watch status takes of the top right corner, its insets included; nothing without one.</param>
/// <param name="BottomInset">Of the bottom badges from the artwork's foot: more over a progress bar.</param>
/// <param name="TextScale">Windows' text size, within the badges' limit.</param>
internal readonly record struct CardBadgeFrame(double Width, double Height, double Scale, double PixelScale, Size Status, double BottomInset, double TextScale);

/// <summary>
/// The profile's badges on a card's artwork, as the web's <c>CardOverlays</c>: laid out at its 185 px poster and scaled to the
/// card, a stack in the top left corner that ends before the watch status, one in the middle of each side, and rows at the
/// foot; in the Edge band style a strip of marks along the top and one along the foot instead. A card has two, one for the
/// foot, which makes way for the buttons under the pointer. A child of its own is the card's status ("NEW"), top right.
/// </summary>
public sealed class CardBadgeLayer : Panel
{
    // The web's, at its 185 px poster: from the artwork's edges, and between two badges side by side.
    private const double Inset = 8;
    private const double EdgeGap = 8;
    // A strip's scrim runs on past its marks by this many insets.
    private const double ScrimInsets = 3;
    private const double RailShare = 0.6;
    private const double DividerWidth = 1;
    private const double DividerHeight = 0.9;
    private const byte DividerAlpha = 102;

    private readonly ScaleTransform _scale = new();
    // The badges' views, ahead of the dividers and the status, with their places.
    private readonly List<(BadgeView Badge, OverlayPosition Position)> _views = [];
    private readonly List<Rectangle> _dividers = [];
    private IReadOnlyList<CardBadge> _badges = [];
    private OverlayPreset _preset = OverlayPreset.Of(OverlayPresetId.Classic);
    private CardBadgeFrame _frame;
    private Rectangle? _scrim;
    private bool _stale;

    public CardBadgeLayer()
    {
        RenderTransform = _scale;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        IsHitTestVisible = false;
        UseLayoutRounding = false;
    }

    /// <summary>The space the badges at the foot take, from the artwork's foot to their top, in the card's pixels; 0 without any.</summary>
    internal double FootHeight { get; private set; }

    internal event EventHandler? FootHeightChanged;

    /// <summary>An image of a badge could not be shown: its reference.</summary>
    internal event EventHandler<string>? ImageLost;

    internal void Show(IReadOnlyList<CardBadge> badges, OverlayPreset preset)
    {
        if (badges.Count == 0 && _badges.Count == 0 && ReferenceEquals(preset, _preset))
        {
            return;
        }
        _badges = badges;
        _preset = preset;
        Refresh();
    }

    internal void Place(CardBadgeFrame frame)
    {
        _frame = frame;
        _scale.ScaleX = _scale.ScaleY = frame.Scale;
        Width = frame.Width / frame.Scale;
        Height = frame.Height / frame.Scale;
        // On a poster smaller than the web's the layer is laid out larger than it is drawn: the margin gives it that room,
        // since a slot narrower than the layer would cut its right side off.
        Margin = new Thickness(0, 0, Math.Min(0, frame.Width - Width), Math.Min(0, frame.Height - Height));
        Refresh();
    }

    private void Refresh()
    {
        _stale = true;
        InvalidateMeasure();
    }

    // The card's own status: every child that is none of the badges' parts.
    private FrameworkElement? Status => Children.Count > 0 && Children[^1] is FrameworkElement { Visibility: Visibility.Visible } last
        && Children.Count > Parts ? last : null;

    private int Parts => (_scrim is null ? 0 : 1) + _views.Count + _dividers.Count;

    protected override Size MeasureOverride(Size availableSize)
    {
        var free = new Size(double.PositiveInfinity, double.PositiveInfinity);
        Status?.Measure(free);
        if (_stale && _frame.Width > 0)
        {
            _stale = false;
            ShowViews();
        }
        // Its own lists, not Children: reading those out of WinUI took as long as measuring them.
        _scrim?.Measure(free);
        foreach (var (badge, _) in _views)
        {
            badge.View.Measure(free);
        }
        foreach (var divider in _dividers)
        {
            divider.Measure(free);
        }
        return _frame.Width > 0 ? new Size(Width, Height) : default;
    }

    // Shows the badges in the views already there where they draw the same: a recycled card mostly shows the same kinds of
    // badge, and making them anew for each card took most of a scrolled card's time.
    private void ShowViews()
    {
        double width = Width;
        double topRoom = TopRoom(width, _preset.IsBand ? EdgeGap : null);
        bool isFitted = TopReserve > 0 && !_preset.IsBand;
        int at = 0;
        foreach (var badge in _badges)
        {
            if (badge.Position == OverlayPosition.TopLeft)
            {
                if (isFitted)
                {
                    foreach (var (part, form) in CardBadgeViews.Fitted(badge, _preset, _frame.TextScale, Density, topRoom))
                    {
                        // Fitted to half a pixel, which must not end its word in an ellipsis.
                        Put(part, form, topRoom + 1);
                    }
                    continue;
                }
            }
            var rail = !_preset.HasFlushRails ? BadgeRail.None
                : badge.Position == OverlayPosition.LeftEdge ? BadgeRail.Left
                : badge.Position == OverlayPosition.RightEdge ? BadgeRail.Right
                : BadgeRail.None;
            double room = badge.Position switch
            {
                OverlayPosition.TopLeft => topRoom,
                OverlayPosition.LeftEdge or OverlayPosition.RightEdge => width * RailShare,
                _ => width - 2 * Inset,
            };
            Put(badge, new BadgeForm(_preset, _frame.TextScale, Density, rail, new BadgeFit(BadgeFitKind.Single)), room);
        }
        while (_views.Count > at)
        {
            Children.RemoveAt(First + at);
            _views.RemoveAt(at);
        }
        ShowBand();

        void Put(CardBadge badge, BadgeForm form, double room)
        {
            var shown = at < _views.Count ? _views[at].Badge : null;
            var view = CardBadgeViews.Reuse(shown, badge, form, OnImageLost);
            view.View.MaxWidth = Math.Max(0, room);
            if (shown is null)
            {
                Children.Insert(First + at, view.View);
                _views.Add((view, badge.Position));
            }
            else
            {
                if (!ReferenceEquals(view, shown))
                {
                    Children[First + at] = view.View;
                }
                _views[at] = (view, badge.Position);
            }
            at++;
        }
    }

    private int First => _scrim is null ? 0 : 1;

    // The screen's pixels in one of the layer's.
    private double Density => _frame.Scale * _frame.PixelScale;

    // A band's scrim, and a divider ahead of each of its marks but the first; both go with another style.
    private void ShowBand()
    {
        int marks = _preset.IsBand ? _views.Count(view => !IsRail(view.Position)) : 0;
        if (marks > 0 && _scrim is null)
        {
            _scrim = new Rectangle { UseLayoutRounding = false };
            Children.Insert(0, _scrim);
        }
        _scrim?.Visibility = marks > 0 ? Visibility.Visible : Visibility.Collapsed;
        while (_dividers.Count > Math.Max(0, marks - 1))
        {
            Children.Remove(_dividers[^1]);
            _dividers.RemoveAt(_dividers.Count - 1);
        }
        while (_dividers.Count < marks - 1)
        {
            var divider = new Rectangle { Fill = CardBadgeViews.Brush(BadgeColor.White with { A = DividerAlpha }), UseLayoutRounding = false };
            Children.Insert(First + _views.Count + _dividers.Count, divider);
            _dividers.Add(divider);
        }
        foreach (var divider in _dividers)
        {
            divider.Width = DividerWidth;
            divider.Height = _preset.FontSize * DividerHeight;
        }
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (_frame.Width <= 0)
        {
            return finalSize;
        }
        double width = Width;
        double height = Height;
        double bottomInset = _frame.BottomInset / _frame.Scale;
        double foot;
        if (_preset.IsBand)
        {
            foot = ArrangeBand(width, height, bottomInset);
        }
        else
        {
            Stack(OverlayPosition.TopLeft, Inset, Inset, alignRight: false);
            foot = ArrangeFoot(width, height, bottomInset);
        }
        double railInset = _preset.HasFlushRails ? 0 : Inset;
        Stack(OverlayPosition.LeftEdge, railInset, null, alignRight: false);
        Stack(OverlayPosition.RightEdge, width - railInset, null, alignRight: true);
        if (Status is { } status)
        {
            // Under the watch status, which has the corner itself.
            double top = _frame.Status.Height > 0 ? _frame.Status.Height / _frame.Scale + _preset.StackGap : Inset;
            status.Arrange(new Rect(width - Inset - status.DesiredSize.Width, top, status.DesiredSize.Width, status.DesiredSize.Height));
        }
        foot *= _frame.Scale;
        if (foot != FootHeight)
        {
            FootHeight = foot;
            FootHeightChanged?.Invoke(this, EventArgs.Empty);
        }
        return finalSize;

        // From the top given, or in the middle of the height.
        void Stack(OverlayPosition position, double x, double? top, bool alignRight)
        {
            var stack = At(position);
            if (stack.Count == 0)
            {
                return;
            }
            double y = top ?? (height - stack.Sum(view => view.DesiredSize.Height) - _preset.StackGap * (stack.Count - 1)) / 2;
            foreach (var view in stack)
            {
                Put(view, alignRight ? x - view.DesiredSize.Width : x, y);
                y += view.DesiredSize.Height + _preset.StackGap;
            }
        }
    }

    // The two bottom corners, level by level; how high they reach.
    private double ArrangeFoot(double width, double height, double bottomInset)
    {
        var left = At(OverlayPosition.BottomLeft);
        var right = At(OverlayPosition.BottomRight);
        if (left.Count + right.Count == 0)
        {
            return 0;
        }
        var (places, rows) = BadgeLayout.BottomRows([.. left.Select(Box)], [.. right.Select(Box)], width - 2 * Inset, EdgeGap, _preset.StackGap);
        int at = 0;
        foreach (var view in left.Concat(right))
        {
            Put(view, Inset + places[at].X, height - bottomInset - rows + places[at].Y);
            at++;
        }
        return bottomInset + rows;
    }

    // A strip of marks along the layer's edge, over a scrim that fades into the artwork: the top one from the left, the foot's
    // in the middle. Marks without room for the whole of them are left out.
    private double ArrangeBand(double width, double height, double bottomInset)
    {
        var top = At(OverlayPosition.TopLeft);
        bool isTop = top.Count > 0;
        IReadOnlyList<FrameworkElement> marks = isTop ? top : [.. At(OverlayPosition.BottomLeft), .. At(OverlayPosition.BottomRight)];
        if (marks.Count == 0)
        {
            _scrim?.Arrange(default);
            return 0;
        }
        double room = isTop ? TopRoom(width, EdgeGap) : width - 2 * Inset;
        double gap = _preset.StackGap;
        int shown = BadgeLayout.BandMarks([.. marks.Select(mark => mark.DesiredSize.Width)], room, gap, DividerWidth);
        double line = marks.Take(shown).Max(mark => mark.DesiredSize.Height);
        double run = marks.Take(shown).Sum(mark => mark.DesiredSize.Width) + (shown - 1) * (2 * gap + DividerWidth);
        double x = isTop ? Inset : (width - run) / 2;
        double y = isTop ? Inset : height - bottomInset - line;
        for (int i = 0; i < marks.Count; i++)
        {
            bool isShown = i < shown;
            if (i > 0)
            {
                var divider = _dividers[i - 1];
                divider.Opacity = isShown ? 1 : 0;
                divider.Arrange(new Rect(x + gap, y + (line - divider.DesiredSize.Height) / 2, DividerWidth, divider.DesiredSize.Height));
                x += isShown ? 2 * gap + DividerWidth : 0;
            }
            Put(marks[i], x, y + (line - marks[i].DesiredSize.Height) / 2, isShown);
            x += isShown ? marks[i].DesiredSize.Width : 0;
        }
        double scrim = isTop ? Math.Max(Inset + line, _frame.Status.Height / _frame.Scale) + ScrimInsets * Inset : ScrimInsets * Inset + line + bottomInset;
        _scrim!.Fill = isTop ? TopScrim : BottomScrim;
        _scrim.Arrange(new Rect(0, isTop ? 0 : height - scrim, width, scrim));
        return isTop ? 0 : bottomInset + line;
    }

    // The width the top left badges have, up to what stands in the right corner.
    private double TopRoom(double width, double? statusGap)
    {
        double reserve = TopReserve;
        double gap = statusGap ?? WatchStatusGap / _frame.Scale;
        return Math.Max(0, width - Inset - (reserve > 0 ? reserve + gap : Inset));
    }

    // The watch status, and the card's own under it, whichever is wider.
    private double TopReserve => Math.Max(_frame.Status.Width / _frame.Scale, Status is { } status ? status.DesiredSize.Width + Inset : 0);

    private const double WatchStatusGap = Core.ViewModels.Cards.WatchStatusLook.Gap;

    private List<FrameworkElement> At(OverlayPosition position) => [.. _views.Where(view => view.Position == position).Select(view => view.Badge.View)];

    private static bool IsRail(OverlayPosition position) => position is OverlayPosition.LeftEdge or OverlayPosition.RightEdge;

    private static BadgeBox Box(FrameworkElement view) => new(0, 0, view.DesiredSize.Width, view.DesiredSize.Height);

    // On whole pixels of the screen, as a badge's picture has them (BadgePanel).
    private void Put(FrameworkElement view, double x, double y, bool isShown = true)
    {
        // A view a band left out may be reused where it shows.
        view.Opacity = isShown ? 1 : 0;
        view.Arrange(new Rect(Snapped(x), Snapped(y), view.DesiredSize.Width, view.DesiredSize.Height));
    }

    private double Snapped(double place) => Math.Round(place * Density) / Density;

    private void OnImageLost(string reference) => ImageLost?.Invoke(this, reference);

    private static LinearGradientBrush TopScrim => field ??= Scrim(isTop: true);

    private static LinearGradientBrush BottomScrim => field ??= Scrim(isTop: false);

    private static LinearGradientBrush Scrim(bool isTop)
    {
        var scrim = new LinearGradientBrush { StartPoint = new Point(0.5, isTop ? 0 : 1), EndPoint = new Point(0.5, isTop ? 1 : 0) };
        scrim.GradientStops.Add(new GradientStop { Color = Dark(0.85), Offset = 0 });
        scrim.GradientStops.Add(new GradientStop { Color = Dark(0.6), Offset = 0.55 });
        scrim.GradientStops.Add(new GradientStop { Color = Dark(0), Offset = 1 });
        return scrim;

        static Windows.UI.Color Dark(double alpha) => CardBadgeViews.Brush(BadgeColor.Rgba(0, 0, 0, alpha)).Color;
    }
}
