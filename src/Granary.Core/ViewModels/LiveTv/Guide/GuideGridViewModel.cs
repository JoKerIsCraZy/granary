using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Guide;

namespace Granary.Core.ViewModels.LiveTv.Guide;

/// <summary>The cell of the guide whose details show.</summary>
public sealed record GuideSelection(string ChannelId, string CellKey);

/// <summary>What the grid asks of the guide it is part of.</summary>
internal interface IGuideGridHost
{
    /// <summary>Now, by the server's clock.</summary>
    DateTimeOffset Now { get; }

    /// <summary>The zone the times are shown in.</summary>
    TvZone Zone { get; }

    /// <summary>The server the channels' logos are at.</summary>
    Uri Server { get; }

    /// <summary>The time on screen changed.</summary>
    void OnViewed(GuideSpan view);

    /// <summary>The grid has its first size, or another width: the guide knows how much time it shows.</summary>
    void OnMeasured();

    /// <summary>The viewer picked a cell, with the mouse or by moving the focus onto it.</summary>
    void Pick(GuideRow row, GuideCell cell, bool byPointer);

    void ShowDetails();

    void Watch(TvChannel channel);

    void ToggleFavorite(TvChannel channel);
}

/// <summary>
/// The guide's grid: channels down, time across (the web's <c>components/tv/GuideGrid.tsx</c>). It knows where everything stands, what
/// part of it is on screen and where the keyboard is; the view draws that part. All measures are the view's own pixels, from the
/// corner where the lanes and the rows begin: the ruler and the column of channels lie outside it.
/// </summary>
public sealed partial class GuideGridViewModel : ObservableObject
{
    /// <summary>How wide a minute is.</summary>
    public const double PerMinute = 5;

    public const double RulerHeight = 36;

    /// <summary>Past the schedule's last instant: room to say that it ends there.</summary>
    public const double TailWidth = 176;

    /// <summary>The column of channels: its usual width, its limits and the step of its arrow keys.</summary>
    public const int UsualColumn = 304;
    public const int MinColumn = 168;
    public const int MaxColumn = 480;
    public const int ColumnStep = 16;

    // The lanes keep at least this much of the grid, whatever width was chosen in a wider window.
    private const double MinLanes = 240;

    private const double RoomyRow = 76;
    private const double CompactRow = 44;
    private const double ShortRow = 60;

    /// <summary>How far before now the guide opens: room for the title of what is on.</summary>
    public static readonly TimeSpan NowLead = TimeSpan.FromMinutes(30);

    private readonly IGuideGridHost _host;
    private GuideSheet? _sheet;
    private double _width;
    private double _height;
    private double _chosenColumn = UsualColumn;
    // The row the list opens at, until it is known how long the list is.
    private (int Row, bool IsCentered)? _opening;
    // Where a channel the viewer looked at moved to, until the list holds that row.
    private int? _movingTo;
    // A channel to bring on screen, until its row is read.
    private string? _revealing;
    private (int First, int Last) _toldRows;
    private GuideSpan _toldView;

    internal GuideGridViewModel(IGuideGridHost host) => _host = host;

    /// <summary>Something of the grid is to be drawn anew: its rows, where it is scrolled to, or where the keyboard stands.</summary>
    public event EventHandler? Changed;

    /// <summary>The keyboard's place moved: the view takes the focus there.</summary>
    public event EventHandler? FocusAsked;

    /// <summary>The time the lanes span: all the server keeps.</summary>
    public GuideSpan Span { get; private set; }

    public double Left { get; private set; }

    public double Top { get; private set; }

    /// <summary>How much of the lanes and of the rows is on screen.</summary>
    public double LanesWidth => Math.Max(0, _width - ColumnWidth);

    public double RowsHeight => _height;

    public double ColumnWidth => Math.Min(_chosenColumn, WidestColumn);

    /// <summary>The widest the column may be in this window: the lanes always have room.</summary>
    public double WidestColumn => _width <= 0 ? MaxColumn : Math.Max(MinColumn, Math.Min(MaxColumn, Math.Floor(_width - MinLanes)));

    public double RowHeight => IsCompact ? CompactRow : IsShort ? ShortRow : RoomyRow;

    /// <summary>Low rows with one line of text: more channels on screen.</summary>
    [ObservableProperty]
    public partial bool IsCompact { get; private set; }

    /// <summary>The window is low: the rows give up some of their air.</summary>
    public bool IsShort { get; private set; }

    /// <summary>How many channels the list has.</summary>
    [ObservableProperty]
    public partial int Total { get; private set; }

    /// <summary>A channel read has a number: then every row keeps the number's place.</summary>
    [ObservableProperty]
    public partial bool IsNumbered { get; private set; }

    /// <summary>The time on screen.</summary>
    public GuideSpan View => new(At(Left), Min(At(Left + LanesWidth), Span.To));

    /// <summary>The first and the last row on screen.</summary>
    public (int First, int Last) Rows => Total == 0 ? (0, 0)
        : (Math.Clamp((int)(Top / RowHeight), 0, Total - 1), Math.Clamp((int)Math.Ceiling((Top + RowsHeight) / RowHeight) - 1, 0, Total - 1));

    public double LanesSpanWidth => X(Span.To);

    /// <summary>The cell whose details show.</summary>
    public GuideSelection? Selected { get; private set; }

    public DateTimeOffset Now => _host.Now;

    public TvZone Zone => _host.Zone;

    /// <summary>How a channel is shown.</summary>
    public TvChannelLook LookOf(TvChannel channel) => TvChannelLook.Of(channel, _host.Server);

    private double MaxLeft => Math.Max(0, LanesSpanWidth + TailWidth - LanesWidth);

    private double MaxTop => Math.Max(0, (Total * RowHeight) - RowsHeight);

    /// <summary>The view has given the grid its room.</summary>
    internal bool IsMeasured => _width > 0 && _height > 0;

    /// <summary>Where an instant stands on the lanes.</summary>
    public double X(DateTimeOffset at) => (at - Span.From).TotalMinutes * PerMinute;

    public DateTimeOffset At(double x) => Span.From + TimeSpan.FromMinutes(x / PerMinute);

    /// <summary>A row of the list; null while it is not read.</summary>
    public GuideRow? RowAt(int index) => _sheet?.RowAt(index);

    public int? PlaceOf(string channelId) => _sheet?.PlaceOf(channelId);

    /// <summary>What on screen could not be read.</summary>
    public IReadOnlyList<GuideFailure> Failures() => _sheet?.Failures() ?? [];

    /// <summary>The view has this much room, without the ruler.</summary>
    /// <param name="isShort">The window is low.</param>
    public void Resize(double width, double height, bool isShort = false)
    {
        if (width == _width && height == _height && isShort == IsShort)
        {
            return;
        }
        bool isWidth = width != _width;
        Refit(() => (_width, _height, IsShort) = (width, height, isShort));
        if (isWidth && IsMeasured)
        {
            _host.OnMeasured();
        }
    }

    /// <summary>The viewer scrolled: by the wheel, a finger or by pulling the guide.</summary>
    public void ScrollTo(double left, double top)
    {
        // Their own way is the way to go, whatever the grid was on its way to.
        _opening = null;
        _movingTo = null;
        _revealing = null;
        DropSteps();
        Scroll(left, top);
    }

    /// <summary>The viewer pulls the guide along: what comes on screen is read where they let go.</summary>
    public void SetDragging(bool isDragging)
    {
        if (isDragging)
        {
            DropSteps();
        }
        _sheet?.SetDragging(isDragging);
    }

    /// <summary>The column of channels gets this wide; it is kept once the viewer lets go of it.</summary>
    public void SetColumn(double width)
    {
        double chosen = double.IsFinite(width) ? Math.Round(Math.Clamp(width, MinColumn, MaxColumn)) : UsualColumn;
        if (chosen != _chosenColumn)
        {
            _chosenColumn = chosen;
            Refit(() => { });
            if (IsMeasured)
            {
                _host.OnMeasured();
            }
        }
    }

    /// <summary>Asks again for what could not be read.</summary>
    [RelayCommand]
    private void Retry() => _sheet?.Retry();

    /// <summary>The time the lanes span, and with it where the grid stands: at now.</summary>
    internal void Begin(GuideSpan span)
    {
        Span = span;
        Left = X(Now - NowLead);
        Tell();
    }

    /// <summary>Shows another list, from <paramref name="row"/> on; or none.</summary>
    /// <param name="isCentered">It opens at a channel, which stands in the middle unless the first screenful has it.</param>
    internal void Show(GuideSheet? sheet, int row = 0, bool isCentered = false)
    {
        if (_sheet is { } old)
        {
            old.Changed -= OnSheetChanged;
            old.Moved -= OnMoved;
        }
        _sheet = sheet;
        DropSteps();
        _movingTo = null;
        _revealing = null;
        _opening = sheet is null ? null : (row, isCentered);
        if (sheet is not null)
        {
            sheet.Changed += OnSheetChanged;
            sheet.Moved += OnMoved;
        }
        OnSheetChanged(sheet, EventArgs.Empty);
    }

    /// <summary>Brings an instant to the left edge; null is now, a little in from it.</summary>
    internal void GoTo(DateTimeOffset? at)
    {
        if (!HasFocus)
        {
            // Tab comes to the cell the jump selects.
            Focus = null;
        }
        DropSteps();
        Scroll(X(at ?? (Now - NowLead)), Top);
    }

    /// <summary>Brings a channel on screen, as soon as its row is read.</summary>
    internal void Reveal(string channelId)
    {
        _revealing = channelId;
        TakeReveal();
        Tell();
    }

    internal void SetCompact(bool isCompact) => Refit(() => IsCompact = isCompact);

    internal void Select(GuideSelection? selected)
    {
        if (Selected != selected)
        {
            Selected = selected;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Time went on: the line of now moves, and with it what is on.</summary>
    internal void Tick() => Changed?.Invoke(this, EventArgs.Empty);

    // The size of the grid or of its rows changes: the time at the left edge and the row at the top stay, and a selected row that
    // was on screen is so afterwards.
    private void Refit(Action change)
    {
        int? selected = Selected is { } cell ? PlaceOf(cell.ChannelId) : null;
        bool wasShown = selected is { } row && IsShown(row);
        double rows = Top / RowHeight;
        change();
        Top = Math.Clamp(rows * RowHeight, 0, MaxTop);
        Left = Math.Clamp(Left, 0, MaxLeft);
        if (wasShown && !IsShown(selected!.Value))
        {
            RevealRow(selected.Value);
        }
        TakeOpening();
        Tell();
    }

    private bool IsShown(int row) => row * RowHeight >= Top - 1 && (row + 1) * RowHeight <= Top + RowsHeight + 1;

    private void OnSheetChanged(object? sender, EventArgs e)
    {
        Total = _sheet?.Total ?? 0;
        IsNumbered = _sheet?.RowsRead().Any(row => !string.IsNullOrEmpty(row.Channel.Number)) == true;
        TakeOpening();
        if (_movingTo is { } moving && moving < Total)
        {
            _movingTo = null;
            Top = moving * RowHeight;
        }
        Top = Math.Clamp(Top, 0, MaxTop);
        TakeReveal();
        TakePendingStep();
        TakePendingRow();
        KeepFocus();
        Tell();
    }

    // The channel the viewer looked at moved in a changed lineup: the grid follows it.
    private void OnMoved(object? sender, int row) => _movingTo = row;

    // One already on the first screenful stays where it is: the list opens at its top. In a low window the middle would leave two
    // half rows around the channel.
    private void TakeOpening()
    {
        if (_opening is not { } opening || Total == 0 || !IsMeasured)
        {
            return;
        }
        _opening = null;
        double top = Math.Min(opening.Row, Total - 1) * RowHeight;
        if (opening.IsCentered)
        {
            top = top + RowHeight <= RowsHeight ? 0 : RowsHeight + RulerHeight < (RowHeight * 3) + RulerHeight ? top : top - ((RowsHeight - RowHeight) / 2);
        }
        Top = Math.Clamp(top, 0, MaxTop);
        Left = Math.Clamp(Left, 0, MaxLeft);
    }

    private void TakeReveal()
    {
        if (_revealing is { } channel && PlaceOf(channel) is { } row && IsMeasured)
        {
            _revealing = null;
            RevealRow(row);
        }
    }

    // The shortest way that shows the whole row.
    private void RevealRow(int row)
    {
        double top = row * RowHeight;
        Top = Math.Clamp(top < Top ? top : top + RowHeight > Top + RowsHeight ? top + RowHeight - RowsHeight : Top, 0, MaxTop);
    }

    private void Scroll(double left, double top)
    {
        (left, top) = (Math.Clamp(left, 0, MaxLeft), Math.Clamp(top, 0, MaxTop));
        if (left != Left || top != Top)
        {
            (Left, Top) = (left, top);
            Tell();
        }
    }

    // What is on screen, for the reads and for the guide around the grid; and the view draws it.
    private void Tell()
    {
        if (IsMeasured && Span != default)
        {
            var view = View;
            // On its way to a row the list does not hold yet, the rows on screen are not what the viewer looks at.
            var rows = _movingTo is null && _opening is null && Total > 0 ? Rows : _toldRows;
            bool isView = view != _toldView;
            (_toldView, _toldRows) = (view, rows);
            if (_movingTo is null && _opening is null && Total > 0)
            {
                _sheet?.See(view, rows.First, rows.Last);
            }
            if (isView)
            {
                _host.OnViewed(view);
            }
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;
}
