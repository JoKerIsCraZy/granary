using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>
/// What the page lists: one list of channels, or the shelves (favorites, each collection, and the channels in none), and the
/// counts and names the server gives them. The counts come from the lists' lengths: the lineup is never read through.
/// </summary>
public sealed partial class LiveTvViewModel
{
    // Channels read at a time.
    private const int ListPage = 50;

    private IReadOnlyList<TvCollection>? _collections;
    private IReadOnlyList<TvGroup> _groups = [];
    private int _uncollected;
    // The counts and collections were read, or could not be: the page goes on without them.
    private bool _isLineupKnown;
    private string? _revision;
    // Moves with the revision: what was asked for before it is an answer about the last one.
    private int _lineupStamp;
    // Counts the reads of the counts and collections, and the last one shown: an older one that comes in later is not.
    private int _lineupReads;
    private int _lineupShown;
    private Task? _reloading;
    private bool _reloadAgain;

    /// <summary>The channels, as cards or rows; with shelves, those in no collection. Null while the page has none to show.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsOtherShelf))]
    public partial OnNowList? List { get; private set; }

    /// <summary>The favorites and the collections, each with its first channels; empty in the other layouts.</summary>
    public ObservableCollection<OnNowShelfViewModel> Shelves { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsOtherShelf))]
    public partial bool IsShelved { get; private set; }

    /// <summary>The channels in no collection stand under a heading of their own, after the shelves.</summary>
    public bool ShowsOtherShelf => IsShelved && List is not null;

    [ObservableProperty]
    public partial string OtherCountText { get; private set; } = "";

    [ObservableProperty]
    public partial int? ChannelCount { get; private set; }

    [ObservableProperty]
    public partial int? FavoriteCount { get; private set; }

    /// <summary>"Checking program titles…": the search may find more in a moment.</summary>
    [ObservableProperty]
    public partial bool IsSearchPartial { get; private set; }

    [ObservableProperty]
    public partial string EmptyTitle { get; private set; } = "";

    [ObservableProperty]
    public partial string EmptyText { get; private set; } = "";

    /// <summary>"Clear search", "All types" or "All groups"; empty when there is nothing to take off.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEmptyAction))]
    public partial string EmptyAction { get; private set; } = "";

    public bool HasEmptyAction => EmptyAction.Length > 0;

    /// <summary>The server refused the search's words: the page offers to clear it, not to ask again.</summary>
    [ObservableProperty]
    public partial bool IsSearchRefused { get; private set; }

    string? IOnNowHost.LineupRevision => _revision;

    /// <summary>The reload a change started, for tests.</summary>
    internal Task Reloading => _reloading ?? Task.CompletedTask;

    private TvFilter ListFilter => new(CollectionId, FavoritesOnly, Group, Kind, _searched.Length > 0 ? _searched : null);

    private IEnumerable<OnNowList> Lists() => Shelves.Select(shelf => shelf.List).Concat(List is { } list ? [list] : []);

    // Shows what the filters, the layout and the lineup ask for; what is shown already stays as it is.
    private void Arrange()
    {
        if (!_feature.IsAvailable || _server is null || _restoring || !IsOnScreen)
        {
            return;
        }
        Layout = _pickedLayout ?? (_isLineupKnown ? (ChannelCount ?? 0) > LongLineup ? OnNowLayout.Shelves : OnNowLayout.Cards : null);
        // Shelves are for the whole lineup: a filter or a search already narrows it.
        bool shelving = Layout is null or OnNowLayout.Shelves && !IsNarrowed;
        if (shelving && !_isLineupKnown)
        {
            CloseLists();
            State = LibraryLoadState.Loading;
            return;
        }
        // Without a shelf besides the channels in no collection, the page is cards.
        bool shelved = shelving && (FavoriteCount > 0 || _collections?.Any(collection => collection.ChannelCount > 0) == true);
        if (shelved)
        {
            ArrangeShelves();
        }
        else
        {
            IsShelved = false;
            CloseShelves();
            ShowList(ListFilter);
            if (List!.State == LibraryLoadState.Idle)
            {
                _ = List.LoadMoreCommand.ExecuteAsync(null);
            }
        }
        ShowListState();
    }

    // The shelves by what is known without reading channels; one that stays keeps its cards and its place.
    private void ArrangeShelves()
    {
        IsShelved = true;
        var wanted = new List<(TvFilter Filter, string Name, int Count)>();
        if (FavoriteCount is > 0 and int favorites)
        {
            wanted.Add((new TvFilter(FavoritesOnly: true), AppText.Get("web.tv.guide.favorites"), favorites));
        }
        wanted.AddRange((_collections ?? []).Where(collection => collection.ChannelCount > 0)
            .Select(collection => (new TvFilter(collection.Id), collection.Name, collection.ChannelCount)));
        for (int at = 0; at < wanted.Count; at++)
        {
            var (filter, name, count) = wanted[at];
            int held = Shelves.Select((shelf, index) => shelf.List.Filter == filter ? index : -1).FirstOrDefault(index => index >= at, -1);
            if (held < 0)
            {
                Shelves.Insert(at, new OnNowShelfViewModel(name, count, NewList(filter, OnNowShelfViewModel.PageSize, OnNowShelfViewModel.MaxPages), SeeAllAsync));
                continue;
            }
            if (held != at)
            {
                Shelves.Move(held, at);
            }
            (Shelves[at].Name, Shelves[at].Count) = (name, count);
        }
        for (int last = Shelves.Count - 1; last >= wanted.Count; last--)
        {
            Shelves[last].List.Close();
            Shelves.RemoveAt(last);
        }
        OtherCountText = AppText.Number(_uncollected);
        if (_uncollected > 0)
        {
            // Read once the end of the shelves comes near.
            ShowList(new TvFilter(Uncollected: true));
        }
        else
        {
            CloseList();
        }
    }

    private void ShowList(TvFilter filter)
    {
        if (List?.Filter == filter)
        {
            return;
        }
        CloseList();
        List = NewList(filter, ListPage, int.MaxValue);
        List.PropertyChanged += OnListChanged;
    }

    private OnNowList NewList(TvFilter filter, int pageSize, int maxPages) => new(this, filter, pageSize, maxPages, _time, _logger);

    private void CloseLists()
    {
        CloseShelves();
        CloseList();
        IsShelved = false;
    }

    private void CloseShelves()
    {
        foreach (var shelf in Shelves)
        {
            shelf.List.Close();
        }
        Shelves.Clear();
    }

    private void CloseList()
    {
        if (List is { } list)
        {
            list.PropertyChanged -= OnListChanged;
            list.Close();
            List = null;
        }
    }

    private void OnListChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => ShowListState();

    // The page stands as its one list does; shelves stand by themselves.
    private void ShowListState()
    {
        if (IsShelved || List is not { } list)
        {
            IsSearchPartial = IsSearchRefused = false;
            State = IsShelved ? LibraryLoadState.Ready : State;
            return;
        }
        IsSearchPartial = list.IsSearchPartial;
        IsSearchRefused = list.IsSearchRefused && list.State == LibraryLoadState.Error;
        // An index that is still being built can find channels after an empty first answer.
        var state = list.State is LibraryLoadState.Idle || (list.State == LibraryLoadState.Empty && list.IsSearchPartial) ? LibraryLoadState.Loading : list.State;
        if (state == LibraryLoadState.Error)
        {
            Message = list.Error;
        }
        else if (state == LibraryLoadState.Empty)
        {
            DescribeEmpty();
        }
        State = state;
    }

    // The web's GuideEmpty.tsx.
    private void DescribeEmpty()
    {
        (string title, string body, string action) =
            _searched.Length > 0 ? ("web.tv.search.empty.title", "web.tv.search.empty.body", "web.tv.search.clear")
            : Kind is not null ? ("web.tv.typeFilter.empty.title", "web.tv.typeFilter.empty.body", "web.tv.typeFilter.all")
            : Group is not null && FavoritesOnly ? ("web.tv.groups.emptyWith.title", "web.tv.groups.emptyWith.body", "web.tv.groups.all")
            : Group is not null ? ("web.tv.groups.empty.title", "web.tv.groups.empty.body", "web.tv.groups.all")
            : FavoritesOnly ? ("web.tv.guide.emptyFavorites.title", "web.tv.guide.emptyFavorites.body", "")
            : CollectionId is not null ? ("web.tv.guide.emptyCollection.title", "web.tv.guide.emptyCollection.body", "")
            : ("web.tv.guide.empty.title", "web.tv.guide.empty.body", "");
        EmptyTitle = AppText.Get(title);
        EmptyText = AppText.Get(body);
        EmptyAction = action.Length > 0 ? AppText.Get(action) : "";
    }

    private Task SeeAllAsync(TvFilter shelf)
    {
        Narrow(shelf.FavoritesOnly, shelf.CollectionId, group: null);
        return Task.CompletedTask;
    }

    private void ForgetLineup()
    {
        _collections = null;
        _groups = [];
        _uncollected = 0;
        _isLineupKnown = false;
        _revision = null;
        _lineupStamp++;
        _reloading = null;
        _reloadAgain = false;
        ChannelCount = FavoriteCount = null;
        ChannelCountText = "";
        TellNames();
    }

    // Another revision means the profile's channels changed: what the header counts is read again, and the lists read their
    // pages on screen again by themselves (OnNowList). The first one an answer of a visit names is only noted.
    private void NoteRevision(string? revision, int asked, bool isChange = false)
    {
        if (string.IsNullOrEmpty(revision) || revision == _revision || asked != _lineupStamp)
        {
            return;
        }
        bool isFirst = _revision is null;
        _revision = revision;
        _lineupStamp++;
        if (!isFirst || isChange)
        {
            foreach (var list in Lists())
            {
                list.Schedule();
            }
            Continue.Refresh();
            _ = ReloadLineupAsync();
        }
    }

    // Once more after the one under way: its answers may be from before the change.
    private Task ReloadLineupAsync()
    {
        if (_reloading is { IsCompleted: false } running)
        {
            _reloadAgain = true;
            return running;
        }
        return _reloading = ReloadAsync(_run.Token);
    }

    private async Task ReloadAsync(CancellationToken token)
    {
        // A lineup that keeps changing is read less and less often.
        for (int again = 0; ; again++)
        {
            _reloadAgain = false;
            await ReadLineupAsync(token);
            if (!_reloadAgain)
            {
                return;
            }
            try
            {
                await Task.Delay(OnNowList.StaleGap * (1 << Math.Min(again, 5)), _time, token);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    // The counts, the collections and the groups. One that cannot be read leaves what is known; the page does without it.
    private async Task ReadLineupAsync(CancellationToken token)
    {
        if (_server?.BaseUri is not { } server)
        {
            return;
        }
        int read = ++_lineupReads;
        var channels = QuietlyAsync(CountAsync(server, TvFilter.All, token));
        var favorites = QuietlyAsync(CountAsync(server, new TvFilter(FavoritesOnly: true), token));
        var collections = QuietlyAsync(ReadCollectionsAsync(server, token));
        var groups = QuietlyAsync(ReadGroupsAsync(server, token));
        await Task.WhenAll(channels, favorites, collections, groups);
        // One that began later is in already: these answers are older.
        if (token.IsCancellationRequested || read < _lineupShown)
        {
            return;
        }
        _lineupShown = read;
        ChannelCount = await channels ?? ChannelCount;
        FavoriteCount = await favorites ?? FavoriteCount;
        ChannelCountText = ChannelCount is { } count ? TvText.Separator + AppText.Get("web.tv.guide.channelCount", ("count", count)) : "";
        if (await collections is { } offered)
        {
            _collections = offered.Items;
            _uncollected = offered.UncollectedCount;
        }
        _groups = await groups ?? _groups;
        _isLineupKnown = true;
        TellNames();
        DropGoneCollection();
        Arrange();
    }

    private async Task<int?> CountAsync(Uri server, TvFilter filter, CancellationToken token)
    {
        int asked = _lineupStamp;
        var page = await WatchedAsync(_api.ListChannelsAsync(server, filter, 1, token));
        NoteRevision(page.LineupRevision, asked);
        return page.Position?.Total;
    }

    private async Task<TvCollectionList?> ReadCollectionsAsync(Uri server, CancellationToken token)
    {
        int asked = _lineupStamp;
        var collections = await WatchedAsync(_api.ListCollectionsAsync(server, includeHidden: false, token));
        NoteRevision(collections.LineupRevision, asked);
        return collections;
    }

    // Every group: a lineup can have thousands. A cursor that expired, or that does not move on, ends the reading.
    private async Task<IReadOnlyList<TvGroup>?> ReadGroupsAsync(Uri server, CancellationToken token)
    {
        var groups = new List<TvGroup>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        string? cursor = null;
        while (true)
        {
            var page = await WatchedAsync(_api.ListGroupsAsync(server, cursor, token));
            int before = groups.Count;
            groups.AddRange(page.Items.Where(group => seen.Add(TvGroups.Key(group.Name))));
            if (page.Page is not { HasMore: true, NextCursor: { Length: > 0 } next } || next == cursor || groups.Count == before)
            {
                return groups;
            }
            cursor = next;
        }
    }

    private async Task<T?> QuietlyAsync<T>(Task<T?> read)
    {
        try
        {
            return await read;
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex))
        {
            _logger.LogWarning(ex, "Could not read a part of the Live TV lineup");
            return default;
        }
    }

    private void TellNames()
    {
        OnPropertyChanged(nameof(ChosenName));
        OnPropertyChanged(nameof(HasChosen));
        OnPropertyChanged(nameof(RemoveLabel));
        OnPropertyChanged(nameof(OffersPicker));
        OnPropertyChanged(nameof(PickerTitle));
        OnPropertyChanged(nameof(CanHideCollection));
        HideCollectionCommand.NotifyCanExecuteChanged();
    }
}
