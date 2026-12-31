using Granary.Core.LiveTv.Guide;

namespace Granary.Core.ViewModels.LiveTv.Guide;

/// <summary>What in a row of the guide the keyboard can be on.</summary>
public enum GuidePart
{
    /// <summary>The channel's name, which watches it.</summary>
    Channel,

    /// <summary>Its star.</summary>
    Favorite,

    /// <summary>A cell of its schedule.</summary>
    Cell,
}

/// <summary>Where the keyboard is in the guide.</summary>
/// <param name="CellKey">The cell's key; empty for the channel and its star.</param>
public sealed record GuideFocus(string ChannelId, GuidePart Part, string CellKey = "");

/// <summary>The keys the guide takes.</summary>
public enum GuideKey
{
    Left,
    Right,
    Up,
    Down,
    PageUp,
    PageDown,
    Home,
    End,

    /// <summary>Watches the channel, or turns its star.</summary>
    Enter,

    /// <summary>Shows the details, or turns the star.</summary>
    Space,
}

// The guide is one place for Tab; inside it the arrows go from channel to channel and from program to program. A step onto time or
// a row that is not read yet waits for it.
public sealed partial class GuideGridViewModel
{
    // How close to an edge a cell is brought, and how much of a wide one must show.
    private const double Edge = 16;
    private const double LeastShown = 80;

    // How far past what is read a step off it scrolls, which is what asks for the time there.
    private const double PastHeld = 120;

    private (string ChannelId, string From, int Way)? _pendingStep;
    private (int Row, DateTimeOffset At, GuidePart Part)? _pendingRow;

    // The instant that moves up and down keep to, so that Down and Up return to the same program.
    private DateTimeOffset? _at;

    // The time of the cell that has the focus, as last read.
    private GuideSpan? _focusTimes;
    private bool _focusWhenRead;

    /// <summary>Where the keyboard is, or was last; null before it came, and once that is gone.</summary>
    public GuideFocus? Focus { get; private set; }

    /// <summary>The focus is in the grid.</summary>
    public bool HasFocus { get; private set; }

    /// <summary>
    /// Where Tab comes into the grid: where the keyboard is, else the selected cell, else the first channel read on screen.
    /// </summary>
    public GuideFocus? TabStop
    {
        get
        {
            if (Holds(Focus))
            {
                return Focus;
            }
            var selected = Selected is { } cell ? new GuideFocus(cell.ChannelId, GuidePart.Cell, cell.CellKey) : null;
            if (Holds(selected))
            {
                return selected;
            }
            var (first, last) = Rows;
            var row = _sheet?.FirstRead(first, last) is { } shown ? RowAt(shown) : _sheet?.RowsRead().FirstOrDefault();
            return row is null ? null : new GuideFocus(row.Channel.Id, GuidePart.Channel);
        }
    }

    /// <summary>The focus came to a part of the grid, or to the grid itself while there is nothing to hold it.</summary>
    /// <param name="reveals">It came by a key: what it came to is brought on screen.</param>
    public void FocusCame(GuideFocus? part, bool reveals = false)
    {
        HasFocus = true;
        if (reveals && part is not null)
        {
            var (left, top) = (Left, Top);
            RevealFocus(part);
            if (left != Left || top != Top)
            {
                Tell();
            }
        }
        if (part is not null && part != Focus)
        {
            Focus = part;
            NoteFocusTimes();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The focus went elsewhere: a step that still waits is not taken.</summary>
    public void FocusWent()
    {
        HasFocus = _focusWhenRead = false;
        DropSteps();
    }

    /// <summary>A click on a cell.</summary>
    public void Click(int index, string cellKey)
    {
        DropSteps();
        if (RowAt(index) is { } row && row.Find(cellKey) is { } cell)
        {
            _at = cell.AnchorAt(Now);
            _host.Pick(row, cell, byPointer: true);
        }
    }

    /// <summary>A click on a channel, or a double click on what it shows.</summary>
    public void Watch(int index)
    {
        if (RowAt(index) is { } row)
        {
            _host.Watch(row.Channel);
        }
    }

    public void ToggleFavorite(int index)
    {
        if (RowAt(index) is { } row)
        {
            _host.ToggleFavorite(row.Channel);
        }
    }

    /// <summary>A key in the grid; false when it has nowhere to go here.</summary>
    public bool Press(GuideKey key)
    {
        if (Focus is not { } focus)
        {
            return false;
        }
        var waiting = _pendingRow;
        DropSteps();
        if (PlaceOf(focus.ChannelId) is not { } index || RowAt(index) is not { } row)
        {
            return false;
        }
        switch (key)
        {
            case GuideKey.Right:
                return StepRight(row, focus);
            case GuideKey.Left:
                return StepLeft(row, focus);
            case GuideKey.Up or GuideKey.Down or GuideKey.PageUp or GuideKey.PageDown:
                return StepRows(key, index, row, focus, waiting);
            case GuideKey.Home when focus.Part != GuidePart.Channel:
                // The timeline has no first program to go to: Left would walk two days back to come here.
                return MoveTo(new GuideFocus(row.Channel.Id, GuidePart.Channel));
            case GuideKey.End when focus.Part == GuidePart.Cell && row.CellAt(View.To - TimeSpan.FromTicks(1)) is { } last:
                // The last one on screen: the schedule itself ends two weeks away.
                MoveTo(row, last);
                _at = last.Start;
                return true;
            case GuideKey.Enter:
                if (focus.Part == GuidePart.Favorite)
                {
                    _host.ToggleFavorite(row.Channel);
                }
                else
                {
                    _host.Watch(row.Channel);
                }
                return true;
            case GuideKey.Space:
                if (focus.Part == GuidePart.Favorite)
                {
                    _host.ToggleFavorite(row.Channel);
                }
                else if ((focus.Part == GuidePart.Cell ? row.Find(focus.CellKey) : row.CellAt(LookedAt())) is { } cell)
                {
                    _host.Pick(row, cell, byPointer: true);
                    _host.ShowDetails();
                }
                return true;
            default:
                return false;
        }
    }

    private bool StepRight(GuideRow row, GuideFocus focus)
    {
        if (focus.Part == GuidePart.Channel)
        {
            return MoveTo(focus with { Part = GuidePart.Favorite });
        }
        if (focus.Part == GuidePart.Favorite)
        {
            // Into the lanes where the viewer is looking, not where the schedule begins.
            return row.CellAt(LookedAt()) is { } looked && MoveTo(row, looked);
        }
        int at = row.IndexOf(focus.CellKey);
        if (at + 1 < row.Cells.Count)
        {
            return MoveTo(row, row.Cells[at + 1]);
        }
        return at >= 0 && row.Held.To < Span.To && StepOff(row, row.Cells[at], 1);
    }

    private bool StepLeft(GuideRow row, GuideFocus focus)
    {
        if (focus.Part == GuidePart.Channel)
        {
            return false;
        }
        if (focus.Part == GuidePart.Favorite)
        {
            return MoveTo(focus with { Part = GuidePart.Channel });
        }
        int at = row.IndexOf(focus.CellKey);
        if (at > 0)
        {
            return MoveTo(row, row.Cells[at - 1]);
        }
        return at == 0 && row.Held.From > Span.From ? StepOff(row, row.Cells[at], -1) : MoveTo(new GuideFocus(row.Channel.Id, GuidePart.Favorite));
    }

    private bool StepRows(GuideKey key, int index, GuideRow row, GuideFocus focus, (int Row, DateTimeOffset At, GuidePart Part)? waiting)
    {
        int distance = key is GuideKey.PageUp or GuideKey.PageDown ? Math.Max(1, (int)(RowsHeight / RowHeight)) : 1;
        int from = waiting?.Row ?? index;
        int to = Math.Clamp(from + (key is GuideKey.Down or GuideKey.PageDown ? distance : -distance), 0, Total - 1);
        if (to == from && waiting is null)
        {
            return false;
        }
        var at = waiting?.At ?? (focus.Part != GuidePart.Cell ? LookedAt() : _at ?? row.Find(focus.CellKey)?.AnchorAt(Now) ?? Now);
        if (focus.Part == GuidePart.Cell)
        {
            _at = at;
        }
        if (RowAt(to) is { } other && other.Held.Holds(at))
        {
            MoveToRow(other, at, focus.Part);
            return true;
        }
        // The row and its time come on screen, which is what asks for them.
        _pendingRow = (to, at, focus.Part);
        RevealRow(to);
        double x = X(at);
        if (x < Left || x >= Left + LanesWidth)
        {
            Left = Math.Clamp(x - (LanesWidth / 2), 0, MaxLeft);
        }
        Tell();
        return true;
    }

    // Waits for the time past the row's last or first cell read, and brings its edge on screen.
    private bool StepOff(GuideRow row, GuideCell from, int way)
    {
        _pendingStep = (row.Channel.Id, from.Key, way);
        Scroll(way > 0 ? X(row.Held.To) - LanesWidth + PastHeld : X(row.Held.From) - PastHeld, Top);
        return true;
    }

    // The cell after the one the step left, which the read may also have made longer.
    private void TakePendingStep()
    {
        if (_pendingStep is not { } step)
        {
            return;
        }
        if (PlaceOf(step.ChannelId) is not { } index || RowAt(index) is not { } row || row.IndexOf(step.From) is not (>= 0 and var at))
        {
            _pendingStep = null;
            return;
        }
        if (at + step.Way >= 0 && at + step.Way < row.Cells.Count)
        {
            _pendingStep = null;
            MoveTo(row, row.Cells[at + step.Way]);
        }
    }

    private void TakePendingRow()
    {
        if (_pendingRow is { } step && RowAt(step.Row) is { } row && row.Held.Holds(step.At))
        {
            _pendingRow = null;
            MoveToRow(row, step.At, step.Part);
        }
    }

    // A move up or down keeps Watch and the details on the channel, also from its name or its star.
    private void MoveToRow(GuideRow row, DateTimeOffset at, GuidePart part)
    {
        var cell = row.CellAt(at);
        MoveTo(part == GuidePart.Cell && cell is not null ? new GuideFocus(row.Channel.Id, part, cell.Key)
            : new GuideFocus(row.Channel.Id, part == GuidePart.Cell ? GuidePart.Channel : part));
        if (cell is not null)
        {
            _host.Pick(row, cell, byPointer: false);
        }
    }

    private bool MoveTo(GuideRow row, GuideCell cell)
    {
        _at = cell.AnchorAt(Now);
        MoveTo(new GuideFocus(row.Channel.Id, GuidePart.Cell, cell.Key));
        _host.Pick(row, cell, byPointer: false);
        return true;
    }

    private bool MoveTo(GuideFocus focus)
    {
        Focus = focus;
        HasFocus = true;
        NoteFocusTimes();
        RevealFocus(focus);
        Tell();
        FocusAsked?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private void RevealFocus(GuideFocus focus)
    {
        if (PlaceOf(focus.ChannelId) is not { } index)
        {
            return;
        }
        RevealRow(index);
        if (focus.Part != GuidePart.Cell || RowAt(index)?.Find(focus.CellKey) is not { } cell)
        {
            return;
        }
        var (left, right) = (X(cell.Start), X(cell.End));
        if (left < Left)
        {
            Left = Math.Clamp(left - Edge, 0, MaxLeft);
        }
        else if (left > Left + LanesWidth - LeastShown || right > Left + LanesWidth)
        {
            Left = Math.Clamp(Math.Min(left - Edge, right - LanesWidth + Edge), 0, MaxLeft);
        }
    }

    // What had the focus is gone: its channel left the list, or the schedule changed under it. The focus goes to the selected cell, or
    // to a channel on screen, so the viewer stays in the grid. A cell whose time is only not read any more is different: it is still
    // where the keyboard is, and gets the focus back when the viewer is there again.
    private void KeepFocus()
    {
        if (_focusWhenRead && HasFocus && Focus is null && TabStop is { } first)
        {
            TakeFocus(first);
            return;
        }
        if (Focus is not { } focus)
        {
            return;
        }
        if (Holds(focus))
        {
            NoteFocusTimes();
            return;
        }
        if (focus.Part == GuidePart.Cell && _focusTimes is { } times && PlaceOf(focus.ChannelId) is { } index && RowAt(index) is { } row && !row.Held.Overlaps(times))
        {
            return;
        }
        Focus = null;
        if (HasFocus)
        {
            if (TabStop is { } other)
            {
                TakeFocus(other);
            }
            else
            {
                _focusWhenRead = true;
            }
        }
    }

    private void TakeFocus(GuideFocus focus)
    {
        _focusWhenRead = false;
        Focus = focus;
        NoteFocusTimes();
        FocusAsked?.Invoke(this, EventArgs.Empty);
    }

    private void NoteFocusTimes()
    {
        if (Focus is { Part: GuidePart.Cell } focus && PlaceOf(focus.ChannelId) is { } index && RowAt(index)?.Find(focus.CellKey) is { } cell)
        {
            _focusTimes = new GuideSpan(cell.Start, cell.End);
        }
        else if (Focus is not { Part: GuidePart.Cell })
        {
            _focusTimes = null;
        }
    }

    private bool Holds(GuideFocus? focus) => focus is not null && PlaceOf(focus.ChannelId) is { } index
        && (focus.Part != GuidePart.Cell || RowAt(index)?.Find(focus.CellKey) is not null);

    // Now while it is on screen, else where the lanes on screen begin. Past the schedule's end there is nothing: its last instant then.
    private DateTimeOffset LookedAt()
    {
        var view = View;
        if (view.Holds(Now))
        {
            return Now;
        }
        var last = Span.To - TimeSpan.FromTicks(1);
        return view.From < Span.From ? Span.From : view.From > last ? last : view.From;
    }

    private void DropSteps()
    {
        _pendingStep = null;
        _pendingRow = null;
    }
}
