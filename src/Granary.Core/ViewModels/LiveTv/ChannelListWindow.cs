using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Watch;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>Where in the view a row comes to stand.</summary>
public enum ChannelListAlign
{
    /// <summary>Only as far as it takes to see it.</summary>
    Nearest,
    Start,
    Center,
}

/// <summary>The list goes to a row.</summary>
/// <param name="Place">Its place in the whole list, from 0.</param>
/// <param name="TakesFocus">The row takes the focus from wherever it is; else only when the list has it.</param>
public sealed record ChannelListMove(int Place, ChannelListAlign Align, bool TakesFocus);

/// <summary>
/// A stretch of one of the profile's lists of channels, with what each shows now: opened anywhere in the list, and lengthened a
/// page at a time either way as the viewer scrolls; the pages furthest behind are let go. The server finds the place, searches
/// and counts, so the list costs the same for a hundred channels and for two hundred thousand (the web's
/// <c>hooks/queries/tvListWindow.ts</c> and <c>ChannelTray.tsx</c>).
/// </summary>
/// <remarks>Used on the UI thread. Every place is one in the whole list, so rows read before those held move nothing.</remarks>
public sealed partial class ChannelListWindow : ObservableObject, IDisposable
{
    /// <summary>Channels read at a time: a few screens of rows.</summary>
    internal const int PageSize = 60;

    /// <summary>The most rows held; a long scroll lets go of those furthest behind.</summary>
    internal const int MostRows = 8 * PageSize;

    /// <summary>More are read when the rows on screen come this close to an end of those held.</summary>
    internal const int NearEnd = 12;

    private readonly Func<TvFilter, TvListPlace, int, CancellationToken, Task<TvOnNowPage>> _read;
    private readonly Func<TvOnNowItem, ChannelRowViewModel> _make;
    private readonly LiveTvClock _clock;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;
    private readonly WatchTimer _wake;
    private CancellationTokenSource _reading = new();
    private TvFilter _filter = TvFilter.All;
    private Opening _opening = new(default, ChannelListAlign.Center, IsLast: false);
    private bool _focusesOnArrival;
    private string? _revision;
    private string? _searchRevision;
    private DateTimeOffset _readAt;
    private int _failures;
    private bool _isLineupOld;
    private bool _isClosed;
    private int _firstShown;
    private int _lastShown = -1;

    internal ChannelListWindow(Func<TvFilter, TvListPlace, int, CancellationToken, Task<TvOnNowPage>> read, Func<TvOnNowItem, ChannelRowViewModel> make,
        LiveTvClock clock, IUiDispatcher dispatcher, TimeProvider time, ILogger logger)
    {
        _read = read;
        _make = make;
        _clock = clock;
        _time = time;
        _logger = logger;
        _wake = new WatchTimer(time, dispatcher);
    }

    // Where the list was opened last, and which of the rows that come is the one meant when no channel is named.
    private sealed record Opening(TvListPlace Place, ChannelListAlign Align, bool IsLast);

    /// <summary>The rows held, in the list's order. Those of the list before stay until another one has answered.</summary>
    public ObservableCollection<ChannelRowViewModel> Rows { get; } = [];

    /// <summary>The place of the first row held in the whole list, from 0.</summary>
    [ObservableProperty]
    public partial int First { get; private set; }

    /// <summary>How many channels the whole list has.</summary>
    [ObservableProperty]
    public partial int Total { get; private set; }

    /// <summary>Ready once the rows held are the ones asked for.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasArrived))]
    public partial LibraryLoadState State { get; private set; }

    public bool HasArrived => State is LibraryLoadState.Ready or LibraryLoadState.Empty;

    /// <summary>The page before the rows held could not be read; it is asked for again when the viewer says so.</summary>
    [ObservableProperty]
    public partial bool HasPreviousFailed { get; private set; }

    /// <summary>As <see cref="HasPreviousFailed"/>, for the page after them.</summary>
    [ObservableProperty]
    public partial bool HasNextFailed { get; private set; }

    [ObservableProperty]
    public partial bool IsReading { get; private set; }

    /// <summary>The server refused the words of the search: asking again answers the same.</summary>
    [ObservableProperty]
    public partial bool IsSearchRefused { get; private set; }

    /// <summary>The server is still building its index of titles: more may be found in a moment.</summary>
    [ObservableProperty]
    public partial bool IsSearchPartial { get; private set; }

    /// <summary>The row Tab stops at; null while no row is held.</summary>
    public ChannelRowViewModel? Active { get; private set; }

    /// <summary>The view scrolls to a row.</summary>
    public event EventHandler<ChannelListMove>? Moved;

    /// <summary>The rows on screen have another place now, by so many rows: the view follows them, and nothing jumps.</summary>
    public event EventHandler<int>? Shifted;

    /// <summary>An answer was of another lineup than the one before.</summary>
    internal event EventHandler? LineupMoved;

    internal bool HasPrevious => First > 0;

    internal bool HasNext => First + Rows.Count < Total;

    private bool IsSearch => !string.IsNullOrWhiteSpace(_filter.Search);

    /// <summary>The read under way, for tests.</summary>
    internal Task Reading { get; private set; } = Task.CompletedTask;

    /// <summary>Shows <paramref name="filter"/>'s channels from <paramref name="place"/>; the rows held stay until it has answered.</summary>
    /// <param name="isLast">The last row that comes is the one meant, not the first.</param>
    internal void Open(TvFilter filter, TvListPlace place, ChannelListAlign align, bool takesFocus, bool isLast = false)
    {
        _filter = filter;
        _opening = new Opening(place, align, isLast);
        _focusesOnArrival = takesFocus;
        _failures = 0;
        HasPreviousFailed = HasNextFailed = false;
        State = LibraryLoadState.Loading;
        Reading = OpenAsync();
    }

    /// <summary>The viewer went elsewhere while the list was on its way: its row leaves the focus there.</summary>
    public void LeaveFocus() => _focusesOnArrival = false;

    /// <summary>Reads the list again where it was opened, after it could not be read.</summary>
    internal void Retry()
    {
        if (State == LibraryLoadState.Error)
        {
            State = LibraryLoadState.Loading;
            Reading = OpenAsync();
        }
    }

    /// <summary>The rows on screen, by their places in the whole list: more are read as they come near an end of those held.</summary>
    public void SetShown(int first, int last)
    {
        if (last < first || (first, last) == (_firstShown, _lastShown))
        {
            return;
        }
        (_firstShown, _lastShown) = (first, last);
        foreach (var row in Shown())
        {
            row.Tick();
        }
        Follow();
    }

    /// <summary>Reads the page before the rows held, or after them, again after it failed.</summary>
    public void RetryPage(bool isNext)
    {
        if (isNext)
        {
            HasNextFailed = false;
        }
        else
        {
            HasPreviousFailed = false;
        }
        Follow();
    }

    /// <summary>The profile's channels or their programs changed: the rows on screen are read again where they stand.</summary>
    internal void Invalidate()
    {
        _isLineupOld = true;
        if (State == LibraryLoadState.Error)
        {
            Retry();
            return;
        }
        Follow();
    }

    /// <summary>Counts the rows on screen on: how long is left, how far the bar is.</summary>
    internal void Tick()
    {
        foreach (var row in Shown())
        {
            row.Tick();
        }
    }

    /// <summary>Puts the focus on the row at <paramref name="place"/>, as far as the rows held go.</summary>
    internal void GoTo(int place)
    {
        if (Rows.Count > 0)
        {
            place = Math.Clamp(place, First, First + Rows.Count - 1);
            Activate(Rows[place - First]);
            Moved?.Invoke(this, new ChannelListMove(place, ChannelListAlign.Nearest, TakesFocus: true));
        }
    }

    /// <summary>The viewer went to this row.</summary>
    internal void Activate(ChannelRowViewModel? row)
    {
        if (Active == row)
        {
            return;
        }
        Active?.IsActive = false;
        Active = row;
        row?.IsActive = true;
    }

    public void Dispose()
    {
        _isClosed = true;
        _reading.Cancel();
        _wake.Dispose();
    }

    private IEnumerable<ChannelRowViewModel> Shown()
    {
        for (int at = Math.Max(0, _firstShown - First); at <= _lastShown - First && at < Rows.Count; at++)
        {
            yield return Rows[at];
        }
    }

    private async Task OpenAsync()
    {
        var opening = _opening;
        if (await ReadAsync(opening.Place, PageSize) is not { } answer)
        {
            return;
        }
        Take(answer);
        HasPreviousFailed = HasNextFailed = false;
        State = Rows.Count == 0 ? LibraryLoadState.Empty : LibraryLoadState.Ready;
        bool focuses = _focusesOnArrival;
        _focusesOnArrival = false;
        if (Rows.Count > 0)
        {
            var row = Rows.FirstOrDefault(row => row.Id == opening.Place.Around) ?? (opening.IsLast ? Rows[^1] : Rows[0]);
            Activate(row);
            // What is on screen now is the last list's: the view says what it shows once it has gone there.
            (_firstShown, _lastShown) = (row.Place, row.Place);
            Moved?.Invoke(this, new ChannelListMove(row.Place, opening.Align, focuses));
        }
        Follow();
    }

    // The rows on screen are out of date: read again around the one in their middle, which stays where it stands.
    private async Task RefreshAsync()
    {
        if (Rows.Count == 0)
        {
            await OpenAsync();
            return;
        }
        var middle = Rows[Math.Clamp(((_firstShown + _lastShown) / 2) - First, 0, Rows.Count - 1)];
        int place = middle.Place;
        // A list that no longer holds the row is read where the row was.
        if (await ReadAsync(new TvListPlace(Around: middle.Id), PageSize, elsewhere: new TvListPlace(Offset: Math.Max(0, place - (PageSize / 2)))) is not { } answer)
        {
            return;
        }
        Take(answer);
        HasPreviousFailed = HasNextFailed = false;
        State = Rows.Count == 0 ? LibraryLoadState.Empty : LibraryLoadState.Ready;
        if (Rows.FirstOrDefault(row => row.Id == middle.Id) is { } still && still.Place != place)
        {
            int by = still.Place - place;
            (_firstShown, _lastShown) = (_firstShown + by, _lastShown + by);
            Shifted?.Invoke(this, by);
        }
        Follow();
    }

    private async Task ReadPageAsync(bool isNext)
    {
        int start = isNext ? First + Rows.Count : Math.Max(0, First - PageSize);
        int limit = isNext ? PageSize : First - start;
        var held = Rows.Select(row => row.Id).ToHashSet(StringComparer.Ordinal);
        var items = new List<TvOnNowItem>();
        TvOnNowPage? answer;
        do
        {
            answer = await ReadAsync(new TvListPlace(Offset: start + items.Count), limit - items.Count, isNext);
            if (answer is null)
            {
                return;
            }
            items.AddRange(answer.Items.Where(item => held.Add(item.Channel.Id)));
            // A page before the rows has to reach them, and the server may cut one short.
        }
        while (!isNext && !_isLineupOld && answer.Items.Count > 0 && items.Count < limit);
        if (_isLineupOld || (!isNext && items.Count < limit))
        {
            // Places of another list than the rows held: these are out of date.
            _isLineupOld = true;
            Follow();
            return;
        }
        for (int at = 0; at < items.Count; at++)
        {
            var row = _make(items[at]);
            row.Place = start + at;
            Rows.Insert(isNext ? Rows.Count : at, row);
        }
        if (!isNext)
        {
            First = start;
        }
        // The end is where the server says it is.
        Total = isNext && items.Count == 0 ? First + Rows.Count : answer.Position?.Total ?? Total;
        while (Rows.Count > MostRows)
        {
            if (!isNext)
            {
                Drop(Rows.Count - 1);
                continue;
            }
            Drop(0);
            First++;
        }
        KeepActive();
        FitNumbers();
        Follow();
    }

    // Every number held fits the column; the longest are cut short.
    private void FitNumbers()
    {
        int widest = Math.Clamp(Rows.Max(row => (int?)row.Channel.Number.Length) ?? 0, 2, 8);
        foreach (var row in Rows)
        {
            row.NumberChars = widest;
        }
    }

    private void Drop(int at)
    {
        if (Rows[at] == Active)
        {
            Activate(null);
        }
        Rows.RemoveAt(at);
    }

    // Null when it could not be read, or when another read took its place.
    private async Task<TvOnNowPage?> ReadAsync(TvListPlace place, int limit, bool? isNext = null, TvListPlace? elsewhere = null)
    {
        _wake.Clear();
        _reading.Cancel();
        var reading = _reading = new CancellationTokenSource();
        IsReading = true;
        if (isNext is null)
        {
            // News that comes while the answer is on its way makes that one old too.
            _isLineupOld = false;
        }
        try
        {
            TvOnNowPage answer;
            try
            {
                answer = await _read(_filter, place, limit, reading.Token);
            }
            catch (SiloApiException ex) when (ex.Status == 404 && place.Around is not null)
            {
                answer = await _read(_filter, elsewhere ?? default, limit, reading.Token);
            }
            // The place is past the end of a list that got shorter: its last page.
            if (isNext is null && answer is { Items.Count: 0, Position: { Total: > 0 and var total } })
            {
                answer = await _read(_filter, new TvListPlace(Offset: Math.Max(0, total - limit)), limit, reading.Token);
            }
            if (reading.IsCancellationRequested || _isClosed)
            {
                return null;
            }
            IsReading = false;
            _failures = 0;
            NoteRevision(answer, isPage: isNext is not null);
            return answer;
        }
        catch (Exception ex) when (ex is OperationCanceledException or ProfileChangedException || LibraryErrors.IsExpected(ex))
        {
            if (!reading.IsCancellationRequested && !_isClosed)
            {
                IsReading = false;
                _logger.LogWarning(ex, "Could not read the channel list");
                Failed(ex, isNext);
            }
            return null;
        }
    }

    private void Failed(Exception error, bool? isNext)
    {
        _readAt = _time.GetUtcNow();
        if (isNext == true)
        {
            HasNextFailed = true;
            // The rows held go on being kept true.
            Follow();
        }
        else if (isNext == false)
        {
            HasPreviousFailed = true;
            Follow();
        }
        else if (State == LibraryLoadState.Loading)
        {
            // The rows of the list before are not this one's.
            IsSearchRefused = IsSearch && error is SiloApiException { Status: 400 or 422, Code: "validation_failed" };
            IsSearchPartial = false;
            Activate(null);
            Rows.Clear();
            First = Total = 0;
            State = LibraryLoadState.Error;
        }
        else
        {
            // What is shown stays, stepped on by the clock; it is tried again by itself.
            _failures++;
            Follow();
        }
    }

    // A page of another lineup, or of another state of the search, makes the rows held old; a list opened anew is of that lineup.
    private void NoteRevision(TvOnNowPage answer, bool isPage)
    {
        bool isOther = answer.LineupRevision is not null && _revision is not null && answer.LineupRevision != _revision;
        _isLineupOld |= isPage && (isOther || answer.SearchRevision != _searchRevision);
        _revision = answer.LineupRevision ?? _revision;
        _searchRevision = answer.SearchRevision;
        if (isOther)
        {
            LineupMoved?.Invoke(this, EventArgs.Empty);
        }
    }

    // The rows held become the answer's. A row whose channel stays is kept, and with it the focus.
    private void Take(TvOnNowPage answer)
    {
        _readAt = _time.GetUtcNow();
        IsSearchRefused = false;
        IsSearchPartial = IsSearch && answer.SearchPartial == true;
        int first = answer.Position?.Offset ?? 0;
        var items = answer.Items.DistinctBy(item => item.Channel.Id).ToList();
        var staying = items.Select(item => item.Channel.Id).ToHashSet(StringComparer.Ordinal);
        for (int at = Rows.Count - 1; at >= 0; at--)
        {
            if (!staying.Contains(Rows[at].Id))
            {
                Drop(at);
            }
        }
        for (int at = 0; at < items.Count; at++)
        {
            int from = at;
            while (from < Rows.Count && Rows[from].Id != items[at].Channel.Id)
            {
                from++;
            }
            if (from == Rows.Count)
            {
                Rows.Insert(at, _make(items[at]));
            }
            else
            {
                if (from != at)
                {
                    // Not Move: an ItemsRepeater takes no notice of one.
                    var row = Rows[from];
                    Rows.RemoveAt(from);
                    Rows.Insert(at, row);
                }
                Rows[at].Update(items[at]);
            }
            Rows[at].Place = first + at;
        }
        First = first;
        Total = Math.Max(answer.Position?.Total ?? 0, first + Rows.Count);
        FitNumbers();
        KeepActive();
    }

    // The keys come back to a row on screen when theirs is no longer held.
    private void KeepActive()
    {
        if (Active is null && Rows.Count > 0)
        {
            Activate(Rows[Math.Clamp(((_firstShown + _lastShown) / 2) - First, 0, Rows.Count - 1)]);
        }
    }

    // What there is to read next: the rows out of date, the page the viewer comes near, or nothing until the clock says so.
    private void Follow()
    {
        _wake.Clear();
        if (_isClosed || IsReading || !HasArrived)
        {
            return;
        }
        var now = _time.GetUtcNow();
        var due = DueAt();
        if (due <= now)
        {
            Reading = RefreshAsync();
            return;
        }
        if (_failures > 0)
        {
            _wake.Set(due - now, Follow);
            return;
        }
        int end = First + Rows.Count;
        if (Rows.Count > 0 && (_lastShown < First || _firstShown >= end) && _lastShown >= 0 && _firstShown < Total)
        {
            // The viewer pulled the scroll bar past the rows held.
            Reading = JumpAsync(Math.Max(0, ((_firstShown + _lastShown) / 2) - (PageSize / 2)));
            return;
        }
        // A page would not fit the rows held once those are out of date: they are read again first.
        if (HasNext && !HasNextFailed && !_isLineupOld && _lastShown >= end - NearEnd)
        {
            Reading = ReadPageAsync(isNext: true);
            return;
        }
        if (HasPrevious && !HasPreviousFailed && !_isLineupOld && _firstShown < First + NearEnd)
        {
            Reading = ReadPageAsync(isNext: false);
            return;
        }
        _wake.Set(due - now, Follow);
    }

    // The rows there, in place of those held: the view already stands where they go.
    private async Task JumpAsync(int offset)
    {
        if (await ReadAsync(new TvListPlace(Offset: Math.Min(offset, Math.Max(0, Total - PageSize))), PageSize) is { } answer)
        {
            Take(answer);
            HasPreviousFailed = HasNextFailed = false;
            State = Rows.Count == 0 ? LibraryLoadState.Empty : LibraryLoadState.Ready;
            Follow();
        }
    }

    // When the rows on screen are to be read again, by this PC's clock: the first program among them ends, the lineup changed,
    // or, for a search, what matches it may have.
    private DateTimeOffset DueAt()
    {
        if (_failures > 0)
        {
            return _readAt + (OnNowList.MinGap * (1 << Math.Min(_failures - 1, 4)));
        }
        if (_isLineupOld)
        {
            return _readAt + OnNowList.StaleGap;
        }
        if (IsSearch)
        {
            return _readAt + (IsSearchPartial ? OnNowList.PartialSearchRefresh : OnNowList.SearchRefresh);
        }
        var change = TvProgramTimes.NextChange(Shown().Select(row => row.Item));
        if (change is not { } at)
        {
            return _readAt + OnNowList.IdleRefresh;
        }
        var ended = at - _clock.Offset + OnNowList.Slack;
        return ended > _readAt + OnNowList.MinGap ? ended : _readAt + OnNowList.MinGap;
    }
}
