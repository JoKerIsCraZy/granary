using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Guide;
using Granary.Core.Texts;
using Granary.Core.ViewModels.LiveTv.Guide;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

namespace Granary.App.Controls.LiveTv.Guide;

// Draws the rows and the time on screen. What was drawn for a channel or a program stays with it while it is on screen; what leaves
// the screen is shown again for what comes, so that a scroll makes next to nothing new.
public sealed partial class GuideGridView
{
    // Drawn past the edges, so that what comes on screen next is there already.
    private const double Overscan = 480;
    private const int SpareRows = 2;

    // A day is a line on the lanes; a few are near the screen at most.
    private const double PlaceholderInset = 12;

    private static readonly Brush Muted = TvLook.Solid(TvLook.Secondary);

    private readonly Dictionary<string, GuideCellView> _cells = new(StringComparer.Ordinal);
    private readonly Stack<GuideCellView> _spareCells = new();
    private readonly Dictionary<string, GuideRowHead> _heads = new(StringComparer.Ordinal);
    private readonly Stack<GuideRowHead> _spareHeads = new();
    private readonly List<FrameworkElement> _placeholders = [];
    private readonly List<Rectangle> _rowLines = [];
    private readonly List<Line> _days = [];
    private readonly List<GuideTickView> _ticks = [];
    private readonly List<Border> _waiting = [];
    private readonly List<Border> _failed = [];
    private readonly Dictionary<string, (int Row, GuideRow Of, GuideCell Cell)> _wanted = new(StringComparer.Ordinal);
    private (double From, double To, GuideSpan Span, TvZone Zone, TextLanguage Language)? _ticksOf;
    private IReadOnlyList<GuideTick> _ticksShown = [];
    private string _pillText = "";
    private double _pillWidth;

    internal string DayLabel() => Rows is { } grid && grid.Span != default ? AppText.Get("web.tv.guide.gridLabel", ("day", grid.Zone.Day(MiddleOf(grid)))) : "";

    // The day most of the screen is on.
    private static DateTimeOffset MiddleOf(GuideGridViewModel grid)
    {
        var middle = grid.View.From + ((grid.View.To - grid.View.From) / 2);
        return middle < grid.Span.From ? grid.Span.From : middle >= grid.Span.To ? grid.Span.To - TimeSpan.FromTicks(1) : middle;
    }

    private void Clear()
    {
        foreach (var key in _cells.Keys.ToList())
        {
            Spare(key);
        }
        foreach (var key in _heads.Keys.ToList())
        {
            SpareHead(key);
        }
        ShowCount(_placeholders, 0);
    }

    private void Draw()
    {
        _isDrawAsked = false;
        if (Guide is not { } guide || !IsLoaded || guide.Grid is not { LanesWidth: > 0, RowsHeight: > 0 } grid || grid.Span == default)
        {
            return;
        }
        double scale = XamlRoot?.RasterizationScale is > 0 and var pixels ? pixels : 1;
        var (left, top) = (Math.Round(grid.Left * scale) / scale, Math.Round(grid.Top * scale) / scale);
        (CellsShift.X, CellsShift.Y, HeadsShift.Y, LinesShift.X, RulerShift.X) = (-left, -top, -top, -left, -left);
        if (ChannelColumn.Width.Value != grid.ColumnWidth)
        {
            ChannelColumn.Width = new GridLength(grid.ColumnWidth);
        }
        // Over the column's line, which is the frame's edge further in.
        Canvas.SetLeft(Handle, grid.ColumnWidth - 7);
        ColumnCount.Text = grid.Total > 0 ? AppText.Number(grid.Total) : "";

        var (first, last) = grid.Total == 0 ? (0, -1) : (Math.Max(0, grid.Rows.First - SpareRows), Math.Min(grid.Total - 1, grid.Rows.Last + SpareRows));
        var stop = grid.TabStop;
        DrawHeads(grid, first, last, stop);
        DrawCells(guide, first, last, stop);
        DrawRowLines(grid, first, last, left, top);
        DrawLines(grid);
        DrawBands(grid, left, top);
        DrawRuler(grid, left);
        PlaceFullName();
        PlaceCard();
    }

    private void DrawHeads(GuideGridViewModel grid, int first, int last, GuideFocus? stop)
    {
        var rows = new Dictionary<string, int>(StringComparer.Ordinal);
        int waiting = 0;
        for (int index = first; index <= last; index++)
        {
            if (grid.RowAt(index) is { } row)
            {
                rows[row.Channel.Id] = index;
            }
            else
            {
                DrawPlaceholder(grid, waiting++, index);
            }
        }
        ShowCount(_placeholders, waiting);
        // Where Tab comes in stays there, wherever the guide was scrolled to.
        if (stop is { Part: not GuidePart.Cell } && grid.PlaceOf(stop.ChannelId) is { } kept && grid.RowAt(kept) is not null)
        {
            rows.TryAdd(stop.ChannelId, kept);
        }
        foreach (var key in _heads.Keys.Where(key => !rows.ContainsKey(key) && !HoldsFocus(_heads[key])).ToList())
        {
            SpareHead(key);
        }
        foreach (var (channel, index) in rows)
        {
            if (!_heads.TryGetValue(channel, out var head))
            {
                _heads[channel] = head = _spareHeads.TryPop(out var spare) ? spare : NewHead();
                head.Visibility = Visibility.Visible;
            }
            var row = grid.RowAt(index)!;
            head.Index = index;
            head.Show(row, grid.LookOf(row.Channel), grid.RowHeight, grid.IsCompact, grid.IsNumbered);
            head.SetTabStop(stop is { Part: not GuidePart.Cell } && stop.ChannelId == channel ? stop.Part : null);
            head.Width = grid.ColumnWidth - 1;
            Canvas.SetTop(head, index * grid.RowHeight);
        }
    }

    private void DrawPlaceholder(GuideGridViewModel grid, int slot, int index)
    {
        if (slot == _placeholders.Count)
        {
            var row = new Grid { Padding = new Thickness(PlaceholderInset, 0, 8, 0), ColumnSpacing = 8, BorderBrush = RowLine, BorderThickness = new Thickness(0, 0, 0, 1) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.Children.Add(new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(6), Background = Muted, VerticalAlignment = VerticalAlignment.Center });
            var bar = new Border { Height = 12, CornerRadius = new CornerRadius(4), Background = Muted, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(bar, 1);
            row.Children.Add(bar);
            AutomationProperties.SetName(row, AppText.Get("web.tv.guide.loading"));
            _placeholders.Add(row);
            Heads.Children.Add(row);
        }
        var shown = _placeholders[slot];
        (shown.Width, shown.Height) = (grid.ColumnWidth - 1, grid.RowHeight);
        Canvas.SetTop(shown, index * grid.RowHeight);
    }

    private void DrawCells(GuideViewModel guide, int first, int last, GuideFocus? stop)
    {
        var grid = guide.Grid;
        _wanted.Clear();
        var (from, to) = (grid.At(grid.Left - Overscan), grid.At(grid.Left + grid.LanesWidth + Overscan));
        for (int index = first; index <= last; index++)
        {
            if (grid.RowAt(index) is not { } row || row.IndexAt(from) is not (>= 0 and var at))
            {
                continue;
            }
            for (; at < row.Cells.Count && row.Cells[at].Start < to; at++)
            {
                if (row.Cells[at].End > from)
                {
                    _wanted[row.Cells[at].Key] = (index, row, row.Cells[at]);
                }
            }
        }
        if (stop is { Part: GuidePart.Cell } && grid.PlaceOf(stop.ChannelId) is { } kept && grid.RowAt(kept) is { } keptRow && keptRow.Find(stop.CellKey) is { } cell)
        {
            _wanted.TryAdd(cell.Key, (kept, keptRow, cell));
        }
        // One that has the focus stays even when its time is not read any more: the focus would go to who knows where.
        foreach (var key in _cells.Keys.Where(key => !_wanted.ContainsKey(key) && !HoldsFocus(_cells[key])).ToList())
        {
            Spare(key);
        }
        var texts = (grid.Zone, AppText.Language);
        foreach (var (key, (index, row, wanted)) in _wanted)
        {
            if (!_cells.TryGetValue(key, out var view))
            {
                _cells[key] = view = _spareCells.TryPop(out var spare) ? spare : NewCell();
                view.Visibility = Visibility.Visible;
            }
            DrawCell(guide, view, index, row, wanted, texts);
            view.IsTabStop = stop is { Part: GuidePart.Cell } && stop.CellKey == key;
        }
        foreach (var spare in _spareCells)
        {
            spare.Visibility = Visibility.Collapsed;
        }
    }

    private static void DrawCell(GuideViewModel guide, GuideCellView view, int index, GuideRow row, GuideCell cell, (TvZone, TextLanguage) texts)
    {
        var grid = guide.Grid;
        var now = grid.Now;
        var (left, right) = (grid.X(cell.Start), grid.X(cell.End));
        double inset = InsetOf(grid.RowHeight);
        double width = Math.Max(2, right - left - 2);
        bool isOn = cell.Holds(now);
        view.Index = index;
        view.Show(new GuideCellFace(row.Channel.Id, cell, TvChannelColors.Known(row.Channel.Color), width, grid.RowHeight - 1 - (2 * inset), grid.IsCompact, isOn, cell.End <= now,
            grid.Selected is { } picked && picked.CellKey == cell.Key, guide.OnlyKind is { } only && TvProgramKinds.Known(cell.Program?.Kind) != only, guide.ColorBy, texts));
        // Its text starts after what the column of channels covers, and never moves for a cell that is off the screen.
        view.Cut(grid.Left > left && grid.Left < right ? grid.Left - left : 0, Math.Clamp(right - grid.Left - grid.LanesWidth, 0, width));
        var hatch = GuideHatch.Of(left, right, grid.Left, grid.LanesWidth);
        view.PlaceHatch(hatch.Left - left - 1, hatch.Width);
        view.SetElapsed(isOn ? (now - cell.Start) / (cell.End - cell.Start) : 0);
        Canvas.SetLeft(view, left + 1);
        Canvas.SetTop(view, (index * grid.RowHeight) + inset);
    }

    private void DrawRowLines(GuideGridViewModel grid, int first, int last, double left, double top)
    {
        double width = Math.Clamp(grid.LanesSpanWidth - left, 0, grid.LanesWidth);
        for (int index = first; index <= last; index++)
        {
            if (index - first == _rowLines.Count)
            {
                var line = new Rectangle { Height = 1, Fill = RowLine };
                _rowLines.Add(line);
                RowLines.Children.Add(line);
            }
            _rowLines[index - first].Width = width;
            Canvas.SetTop(_rowLines[index - first], ((index + 1) * grid.RowHeight) - 1 - top);
        }
        ShowCount(_rowLines, last - first + 1);
    }

    // Now, where the schedule begins and ends, and the midnights near the screen: each as high as the grid.
    private void DrawLines(GuideGridViewModel grid)
    {
        double height = Math.Min(grid.RowsHeight, Math.Max(0, (grid.Total * grid.RowHeight) - grid.Top));
        double now = grid.X(grid.Now);
        NowLine.Height = StartLine.Height = Tail.Height = height;
        NowLine.Visibility = now >= 0 && now < grid.LanesSpanWidth ? Visibility.Visible : Visibility.Collapsed;
        Canvas.SetLeft(NowLine, now);
        // Its lines are not drawn before it is on screen: the schedule's end is two weeks away.
        Tail.Visibility = grid.LanesSpanWidth < grid.Left + grid.LanesWidth ? Visibility.Visible : Visibility.Collapsed;
        Canvas.SetLeft(Tail, grid.LanesSpanWidth);
        int days = 0;
        foreach (var tick in Ticks(grid).Where(tick => tick.IsDay))
        {
            if (days == _days.Count)
            {
                var line = new Line { Stroke = (Brush)Application.Current.Resources["SiloPrimaryBrush"], Opacity = 0.4, StrokeThickness = 1, StrokeDashArray = [4, 3] };
                _days.Add(line);
                Lines.Children.Add(line);
            }
            var day = _days[days++];
            (day.X1, day.X2, day.Y2) = (0.5, 0.5, height);
            Canvas.SetLeft(day, tick.X);
        }
        ShowCount(_days, days);
    }

    private void DrawBands(GuideGridViewModel grid, double left, double top)
    {
        var (first, last) = grid.Rows;
        int waiting = 0;
        int failed = 0;
        foreach (var band in grid.Bands(first, last))
        {
            var shown = band.HasFailed ? BandAt(_failed, failed++, Failed, NewFailed) : BandAt(_waiting, waiting++, Waiting, NewWaiting);
            (shown.Width, shown.Height) = (band.Width, band.Height);
            Canvas.SetLeft(shown, band.Left - left);
            Canvas.SetTop(shown, band.Top - top);
            // Its text stays on screen while the rows it is of go up.
            shown.Padding = new Thickness(12, 12 + Math.Clamp(top - band.Top, 0, Math.Max(0, band.Height - grid.RowHeight)), 12, 0);
        }
        ShowCount(_waiting, waiting);
        ShowCount(_failed, failed);

        static Border BandAt(List<Border> bands, int at, Canvas layer, Func<Border> make)
        {
            if (at == bands.Count)
            {
                var band = make();
                bands.Add(band);
                layer.Children.Add(band);
            }
            return bands[at];
        }
    }

    private static Border NewWaiting()
    {
        var text = NewLabel(12, "SiloMutedBrush");
        text.Text = AppText.Get("web.tv.guide.loadingMore");
        var band = new Border { Background = TvLook.Solid(TvLook.WithAlpha(TvLook.Secondary, 0.4)), Child = text };
        band.Loaded += (sender, _) => SkeletonPulse.Start((Border)sender);
        return band;
    }

    private Border NewFailed()
    {
        var text = NewLabel(14, "SiloMutedBrush");
        text.FontFamily = (FontFamily)Application.Current.Resources["SiloFontRegular"];
        text.FontWeight = Microsoft.UI.Text.FontWeights.Normal;
        text.Text = AppText.Get("web.tv.guide.loadFailed");
        text.VerticalAlignment = VerticalAlignment.Center;
        var again = new Button
        {
            Style = (Style)Application.Current.Resources["SiloTvButtonStyle"], Content = AppText.Get("common.tryAgain"), FontSize = 12, Padding = new Thickness(12, 6, 12, 6),
            Background = TvLook.Solid(TvLook.Secondary),
        };
        again.Click += (_, _) => Rows?.RetryCommand.Execute(null);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Top, Children = { text, again } };
        return new Border { Background = TvLook.Solid(TvLook.Card), Child = row };
    }

    private static TextBlock NewLabel(double size, string brush) => new()
    {
        FontSize = size, Foreground = (Brush)Application.Current.Resources[brush], FontFamily = (FontFamily)Application.Current.Resources["SiloFontSemiBold"],
        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
    };

    private void DrawRuler(GuideGridViewModel grid, double left)
    {
        Canvas.SetLeft(RulerEnd, grid.LanesSpanWidth);
        string text = AppText.Get("web.tv.guide.nowLine", ("time", grid.Zone.Time(grid.Now)));
        if (text != _pillText)
        {
            _pillText = NowPillText.Text = text;
            NowPillText.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
            _pillWidth = Math.Ceiling(NowPillText.DesiredSize.Width);
        }
        var pill = GuideRuler.Pill(grid, _pillWidth + 16);
        NowPill.Visibility = pill is null ? Visibility.Collapsed : Visibility.Visible;
        if (pill is { } shown)
        {
            NowPill.Width = shown.Width;
            // Too little room for the words: the time alone.
            NowPillText.Text = _pillWidth + 8 > shown.Width ? grid.Zone.Time(grid.Now) : _pillText;
            Canvas.SetLeft(NowPill, shown.Left - left);
        }
        int count = 0;
        foreach (var tick in Ticks(grid))
        {
            if (count == _ticks.Count)
            {
                var added = new GuideTickView();
                _ticks.Add(added);
                Ruler.Children.Add(added);
            }
            var view = _ticks[count++];
            view.Show(tick, GuideRuler.ShowsLabel(tick, grid, pill));
            Canvas.SetLeft(view, tick.X);
        }
        ShowCount(_ticks, count);
        AutomationProperties.SetName(RulerView, AppText.Get("web.tv.guide.timeColumn", ("day", grid.Zone.Day(grid.View.From)), ("start", grid.Zone.Time(grid.View.From)),
            ("end", grid.Zone.Time(grid.View.To))));
    }

    // The half hours and days near the screen: the same ones until the guide has moved by a half hour.
    private IReadOnlyList<GuideTick> Ticks(GuideGridViewModel grid)
    {
        double step = GuideTimes.Step.TotalMinutes * GuideGridViewModel.PerMinute;
        var of = ((Math.Floor(grid.Left / step) - 1) * step, (Math.Ceiling((grid.Left + grid.LanesWidth) / step) + 1) * step, grid.Span, grid.Zone, AppText.Language);
        if (_ticksOf != of)
        {
            _ticksOf = of;
            _ticksShown = GuideRuler.Ticks(grid, Math.Max(0, of.Item1), of.Item2);
        }
        return _ticksShown;
    }

    private GuideCellView NewCell()
    {
        var cell = new GuideCellView { Activated = OnCellActivated };
        cell.InfoPointed += OnInfoPointed;
        Cells.Children.Add(cell);
        return cell;
    }

    private GuideRowHead NewHead()
    {
        var head = new GuideRowHead();
        head.Watched += (sender, _) => Rows?.Watch(((GuideRowHead)sender!).Index);
        head.FavoriteTurned += OnFavoriteTurned;
        Heads.Children.Add(head);
        return head;
    }

    private void Spare(string key)
    {
        if (_cells.Remove(key, out var cell))
        {
            cell.Leave();
            cell.IsTabStop = false;
            _spareCells.Push(cell);
        }
    }

    private void SpareHead(string key)
    {
        if (_heads.Remove(key, out var head))
        {
            head.SetTabStop(null);
            head.Visibility = Visibility.Collapsed;
            _spareHeads.Push(head);
        }
    }

    // The first of them show, and the rest wait for when there are more again.
    private static void ShowCount<T>(List<T> elements, int count) where T : UIElement
    {
        for (int at = 0; at < elements.Count; at++)
        {
            elements[at].Visibility = at < count ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    /// <summary>A half hour or a new day on the ruler.</summary>
    private sealed partial class GuideTickView : Grid
    {
        private readonly TextBlock _text = NewLabel(12, "SiloMutedBrush");
        private GuideTick? _tick;

        public GuideTickView()
        {
            Height = GuideGridViewModel.RulerHeight - 1;
            _text.VerticalAlignment = VerticalAlignment.Center;
            _text.Margin = new Thickness(8, 0, 4, 0);
            Typography.SetNumeralAlignment(_text, FontNumeralAlignment.Tabular);
            Children.Add(_text);
        }

        public void Show(GuideTick tick, bool showsLabel)
        {
            _text.Opacity = showsLabel ? 1 : 0;
            if (tick == _tick)
            {
                return;
            }
            _tick = tick;
            _text.Text = tick.Text;
            var resources = Application.Current.Resources;
            _text.FontFamily = (FontFamily)resources[tick.IsDay ? "SiloFontSemiBold" : "SiloFontMedium"];
            _text.FontWeight = tick.IsDay ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Medium;
            _text.Foreground = (Brush)resources[tick.IsDay ? "SiloForegroundBrush" : "SiloMutedBrush"];
            BorderBrush = tick.IsDay ? (Brush)resources["SiloPrimaryBrush"] : TvLook.Solid(TvLook.Border);
            BorderThickness = new Thickness(tick.IsDay ? 2 : 1, 0, 0, 0);
            Canvas.SetZIndex(this, tick.IsDay ? 1 : 0);
        }
    }
}
