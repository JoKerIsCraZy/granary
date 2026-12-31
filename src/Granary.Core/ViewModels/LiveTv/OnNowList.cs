using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>
/// Channels with what they show now: the whole page's list, or a shelf's. It is read a page at a time by its place in the
/// server's list, as far as the viewer comes, and never read through. The pages on screen are read again when a program on
/// them ends; one off screen when it comes back. A search is read again while it is shown, since what matches it changes
/// with what is on (the web's <c>useTVOnNowBlocks</c> and <c>useRefreshAt</c>).
/// </summary>
public sealed partial class OnNowList : ObservableObject
{
    // A moment past the instant, so the server has moved on when it is asked.
    internal static readonly TimeSpan Slack = TimeSpan.FromSeconds(1);

    // Programs can be seconds long: having run out reads a page again at most this often.
    internal static readonly TimeSpan MinGap = TimeSpan.FromSeconds(20);

    // Channels that name no program and nothing next give no instant to wait for.
    internal static readonly TimeSpan IdleRefresh = TimeSpan.FromMinutes(5);

    // What matches a search changes as programs start; sooner while the server still builds its index of titles.
    internal static readonly TimeSpan SearchRefresh = TimeSpan.FromSeconds(60);
    internal static readonly TimeSpan PartialSearchRefresh = TimeSpan.FromSeconds(5);

    // The lineup changed: read again at once, but never in a tight loop while it keeps changing.
    internal static readonly TimeSpan StaleGap = TimeSpan.FromSeconds(2);

    private readonly IOnNowHost _host;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;
    private readonly int _pageSize;
    private readonly int _maxPages;
    // The pages read so far, from the first on; their cards stand in Cards one after the other.
    private readonly List<Page> _pages = [];
    private readonly CancellationTokenSource _closed = new();
    private CancellationTokenSource? _wake;
    private string? _searchRevision;
    private bool _isActive = true;
    private bool _isInView = true;
    private int _firstShown;
    private int _lastShown;
    private int _failures;
    // Counts what made the pages stale, for a read to tell whether it began before.
    private int _invalidations;

    internal OnNowList(IOnNowHost host, TvFilter filter, int pageSize, int maxPages, TimeProvider time, ILogger logger)
    {
        _host = host;
        Filter = filter;
        _pageSize = pageSize;
        _maxPages = maxPages;
        _time = time;
        _logger = logger;
        _lastShown = pageSize - 1;
    }

    public TvFilter Filter { get; }

    public ObservableCollection<OnNowCardViewModel> Cards { get; } = [];

    /// <summary>How many channels the whole list has; null until the server said.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanLoadMore))]
    public partial int? Total { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoading), nameof(CanLoadMore))]
    public partial LibraryLoadState State { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanLoadMore))]
    public partial bool IsReading { get; private set; }

    /// <summary>Why the first page, or the next one, could not be read; empty otherwise. Scrolling asks no more until Try again.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError), nameof(CanLoadMore))]
    public partial string Error { get; private set; } = "";

    /// <summary>The server refused the words of the search: asking again answers the same.</summary>
    [ObservableProperty]
    public partial bool IsSearchRefused { get; private set; }

    /// <summary>The server is still building its index of titles: more may be found in a moment.</summary>
    [ObservableProperty]
    public partial bool IsSearchPartial { get; private set; }

    /// <summary>Some channel has a number: the list keeps a column for them.</summary>
    [ObservableProperty]
    public partial bool HasNumbers { get; private set; }

    public bool HasError => Error.Length > 0;

    /// <summary>Not read yet: its places stand for the cards.</summary>
    public bool IsLoading => State is LibraryLoadState.Idle or LibraryLoadState.Loading;

    /// <summary>There are more channels than those read.</summary>
    public bool CanLoadMore => !IsReading && !HasError && _pages.Count < _maxPages && State is LibraryLoadState.Idle or LibraryLoadState.Ready
        && (Total is null || Cards.Count < Total);

    private bool IsSearch => Filter.Kind is not null || !string.IsNullOrWhiteSpace(Filter.Search);

    /// <summary>The read in flight, for tests.</summary>
    internal Task Reading { get; private set; } = Task.CompletedTask;

    /// <summary>Reads the next page, when the end of the list comes near or the viewer asks for more.</summary>
    [RelayCommand]
    private Task LoadMoreAsync()
    {
        if (!CanLoadMore)
        {
            return Task.CompletedTask;
        }
        return Reading = ReadAsync(_pages.Count);
    }

    [RelayCommand]
    private Task RetryAsync()
    {
        if (IsReading || !HasError)
        {
            return Task.CompletedTask;
        }
        Error = "";
        if (State == LibraryLoadState.Error)
        {
            State = LibraryLoadState.Idle;
        }
        return LoadMoreAsync();
    }

    /// <summary>The cards on screen, by their places: only their pages are kept up to date.</summary>
    public void SetShown(int first, int last)
    {
        if (first < 0 || last < first || (first, last) == (_firstShown, _lastShown))
        {
            return;
        }
        var before = (First: _firstShown, Last: _lastShown);
        (_firstShown, _lastShown) = (first, last);
        for (int at = first; at <= last && at < Cards.Count; at++)
        {
            // One that comes into view has been standing still since it left.
            if (at < before.First || at > before.Last)
            {
                Cards[at].Tick();
            }
        }
        Schedule();
    }

    /// <summary>Counts the cards on screen on: how long is left, how far the bar is.</summary>
    internal void Tick()
    {
        for (int at = _firstShown; at <= _lastShown && at < Cards.Count; at++)
        {
            Cards[at].Tick();
        }
    }

    /// <summary>What was read may be out of date (the schedule or the lineup changed): the pages on screen are read again, the others when they come back.</summary>
    internal void Invalidate()
    {
        _invalidations++;
        foreach (var page in _pages)
        {
            page.IsStale = true;
        }
        Schedule();
    }

    /// <summary>The page went out of sight, or came back: only a list in sight is kept up to date.</summary>
    internal void SetActive(bool isActive)
    {
        _isActive = isActive;
        Schedule();
    }

    /// <summary>A shelf that scrolled away stops reading until it is back, whether or not the page is on screen.</summary>
    public void SetInView(bool isInView)
    {
        if (_isInView != isInView)
        {
            _isInView = isInView;
            if (isInView)
            {
                Tick();
            }
            Schedule();
        }
    }

    /// <summary>Another list took its place: whatever is still on its way is dropped.</summary>
    internal void Close()
    {
        _isActive = false;
        _wake?.Cancel();
        _closed.Cancel();
    }

    internal IEnumerable<OnNowCardViewModel> CardsOf(string channelId) => Cards.Where(card => card.Item.Channel.Id == channelId);

    private async Task ReadAsync(int index)
    {
        bool isNew = index == _pages.Count;
        int invalidations = _invalidations;
        IsReading = true;
        if (Cards.Count == 0 && isNew)
        {
            State = LibraryLoadState.Loading;
        }
        try
        {
            // By the places the server gave, which a page that came short does not shift.
            var answer = await _host.ReadAsync(Filter, index * _pageSize, _pageSize, _closed.Token);
            if (_closed.IsCancellationRequested)
            {
                return;
            }
            _failures = 0;
            Show(index, answer);
            // What changed since it was asked for may not be in it.
            _pages[index].IsStale = invalidations != _invalidations;
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex))
        {
            if (_closed.IsCancellationRequested)
            {
                return;
            }
            _logger.LogWarning(ex, "Could not read what is on now");
            if (isNew)
            {
                IsSearchRefused = IsSearch && ex is SiloApiException { Status: 400 or 422, Code: "validation_failed" };
                Error = BrowseFailureText.Describe(ex, AppText.Get("web.tv.onNow.loadFailed"));
                State = Cards.Count == 0 ? LibraryLoadState.Error : LibraryLoadState.Ready;
            }
            else
            {
                // What is shown stays, and says itself when a program has ended; the read is tried again by itself.
                _failures++;
                _pages[index].ReadAt = _time.GetUtcNow();
            }
        }
        finally
        {
            IsReading = false;
        }
        Schedule();
    }

    private void Show(int index, TvOnNowPage answer)
    {
        if (index == _pages.Count)
        {
            _pages.Add(new Page());
        }
        var page = _pages[index];
        int start = _pages.Take(index).Sum(p => p.Count);
        int count = answer.Items.Count;
        for (int at = 0; at < count; at++)
        {
            var item = answer.Items[at];
            int place = start + at;
            if (at >= page.Count)
            {
                Cards.Insert(place, new OnNowCardViewModel(item, _host));
            }
            else if (Cards[place].Item.Channel.Id == item.Channel.Id)
            {
                Cards[place].Update(item);
            }
            else
            {
                Cards[place] = new OnNowCardViewModel(item, _host);
            }
        }
        for (int extra = page.Count - 1; extra >= count; extra--)
        {
            Cards.RemoveAt(start + extra);
        }
        page.Count = count;
        page.ReadAt = _time.GetUtcNow();
        page.Due = TvProgramTimes.NextChange(answer.Items);
        page.Revision = answer.LineupRevision;
        if (answer.Page?.HasMore != true)
        {
            // The list became shorter: the pages after its end are gone.
            RemovePagesAfter(index);
        }
        HasNumbers |= answer.Items.Any(item => !string.IsNullOrEmpty(item.Channel.Number));
        IsSearchPartial = IsSearch && answer.SearchPartial == true;
        if (IsSearch && answer.SearchRevision != _searchRevision)
        {
            // Another order: the other pages are of the last one.
            _searchRevision = answer.SearchRevision;
            foreach (var other in _pages.Where(other => other != page))
            {
                other.IsStale = true;
            }
        }
        Total = answer.Position?.Total ?? (answer.Page?.HasMore == true ? null : Cards.Count);
        State = Cards.Count == 0 ? LibraryLoadState.Empty : LibraryLoadState.Ready;
        OnPropertyChanged(nameof(CanLoadMore));
    }

    private void RemovePagesAfter(int index)
    {
        for (int last = _pages.Count - 1; last > index; last--)
        {
            for (int count = _pages[last].Count; count > 0; count--)
            {
                Cards.RemoveAt(Cards.Count - 1);
            }
            _pages.RemoveAt(last);
        }
    }

    /// <summary>Reads the first page on screen that is out of date, or waits until one is.</summary>
    internal void Schedule()
    {
        _wake?.Cancel();
        _wake = null;
        if (!_isActive || !_isInView || IsReading || _pages.Count == 0)
        {
            return;
        }
        var now = _time.GetUtcNow();
        DateTimeOffset? next = null;
        int start = 0;
        for (int index = 0; index < _pages.Count; index++)
        {
            var page = _pages[index];
            // An empty list has no card on screen; it is asked again all the same.
            bool isShown = (start <= _lastShown && start + page.Count > _firstShown) || Cards.Count == 0;
            start += page.Count;
            if (!isShown)
            {
                continue;
            }
            var due = DueAt(page);
            if (due <= now)
            {
                Reading = ReadAsync(index);
                return;
            }
            next = next is { } sooner && sooner <= due ? sooner : due;
        }
        if (next is { } at)
        {
            _wake = new CancellationTokenSource();
            _ = WakeAsync(at - now, _wake.Token);
        }
    }

    private async Task WakeAsync(TimeSpan wait, CancellationToken token)
    {
        try
        {
            await Task.Delay(wait, _time, token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        if (!token.IsCancellationRequested)
        {
            Schedule();
        }
    }

    // When a page is to be read again, by this PC's clock.
    private DateTimeOffset DueAt(Page page)
    {
        if (_failures > 0)
        {
            return page.ReadAt + (MinGap * (1 << Math.Min(_failures - 1, 4)));
        }
        if (page.IsStale || (page.Revision is { } revision && _host.LineupRevision is { } held && revision != held))
        {
            return page.ReadAt + StaleGap;
        }
        var ended = page.Due is { } due ? Later(_host.ToLocal(due) + Slack, page.ReadAt + MinGap) : page.ReadAt + IdleRefresh;
        if (!IsSearch)
        {
            return ended;
        }
        var searched = page.ReadAt + (IsSearchPartial ? PartialSearchRefresh : SearchRefresh);
        return searched < ended ? searched : ended;
    }

    private static DateTimeOffset Later(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;

    private sealed class Page
    {
        public int Count { get; set; }

        /// <summary>When it was last asked for, by this PC's clock.</summary>
        public DateTimeOffset ReadAt { get; set; }

        /// <summary>When the first program on it ends, by the server's clock.</summary>
        public DateTimeOffset? Due { get; set; }

        /// <summary>The lineup it was read under.</summary>
        public string? Revision { get; set; }

        public bool IsStale { get; set; }
    }
}
