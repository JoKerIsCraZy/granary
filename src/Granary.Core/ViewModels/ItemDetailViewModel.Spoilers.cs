using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api.Catalog;
using Granary.Core.Playback;
using Granary.Core.Settings;
using Granary.Core.ViewModels.Cards;
using Granary.Core.ViewModels.Detail;

namespace Granary.Core.ViewModels;

// Spoiler protection on the page, as the web's EpisodeCarousel and EpisodeContent apply the profile's
// switches (EpisodeSpoilerSettings): an unwatched episode's still blurred and its description left out, the page's own
// episode's description behind "Show it". While the page shows it follows the switches, and the viewer's state: a stop of
// the player above it, as Silo's apps read their page again once the player is gone (Android's refreshOnReturn, Apple's
// reload after the player's cleanup), or a start or a watched mark elsewhere moves the Play pill, the progress and the blur.
public sealed partial class ItemDetailViewModel
{
    /// <summary>How long the page waits after a change elsewhere before it reads the viewer's state again: a burst is read once.</summary>
    public static readonly TimeSpan RefreshDelay = TimeSpan.FromMilliseconds(400);

    // The episode whose description the viewer asked to see: a reveal lasts for that episode, not the next one.
    private string? _revealedOverviewId;
    private bool _isActive;
    private bool _isReportingOwnChange;
    // Counts the page's own watched changes: a read of the state that began before one does not put the old state back.
    private int _watchEdits;
    // A change not read yet: it came while the page loaded, marked watched, or lay under the player.
    private bool _watchStateStale;
    // The load is done, its sections too: a read of the viewer's state may follow.
    private bool _isLoaded;
    private ITimer? _refreshTimer;
    private CancellationTokenSource? _refresh;

    /// <summary>The episode's own description is hidden until it is started; <see cref="RevealOverviewCommand"/> shows it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsOverview))]
    public partial bool IsOverviewHidden { get; private set; }

    /// <summary>
    /// The season is not the one on screen: it reads no change of the viewer's state until the page shows it again, then what
    /// changed meanwhile.
    /// </summary>
    internal bool IsSuspended
    {
        get;
        set
        {
            field = value;
            ReadMissingRequest();
            if (!value)
            {
                RefreshIfStale();
            }
        }
    }

    /// <summary>The read of the viewer's state after a change elsewhere, for tests.</summary>
    internal Task Refreshing { get; private set; } = Task.CompletedTask;

    private EpisodeSpoilers Spoilers => _spoilers?.Shown ?? EpisodeSpoilers.Off;

    /// <summary>The page shows: follow the spoiler switches and the viewer's state, and show switches changed while away.</summary>
    public void Activate()
    {
        if (_isActive)
        {
            return;
        }
        _isActive = true;
        _spoilers?.PropertyChanged += OnSpoilersChanged;
        _changes?.Changed += OnViewerStateChanged;
        ShowSpoilers();
        FollowTitlePage();
        ReadMissingRequest();
    }

    /// <summary>
    /// The page left: stop following, and drop a read of the state, the placing of missing episodes and the read of the next
    /// airing on their way.
    /// </summary>
    public void Deactivate()
    {
        Shuffle.Reset();
        StopPlacing();
        StopNextAiring();
        if (!_isActive)
        {
            return;
        }
        _isActive = false;
        ReadMissingRequest();
        LeaveTitlePage();
        _spoilers?.PropertyChanged -= OnSpoilersChanged;
        _changes?.Changed -= OnViewerStateChanged;
        _refreshTimer?.Dispose();
        _refreshTimer = null;
        _refresh?.Cancel();
        _refresh?.Dispose();
        _refresh = null;
        _watchStateStale = false;
    }

    [RelayCommand]
    private void RevealOverview()
    {
        _revealedOverviewId = _contentId;
        ShowOverview();
    }

    private void ShowSpoilers()
    {
        if (_listsEpisodes)
        {
            ShowEpisodeCards();
        }
        ShowBackdrop();
        ShowOverview();
    }

    // An episode's own description, while the episode is neither played nor started, unless the viewer asked to see it; the
    // Info dialog leaves it out then too.
    private void ShowOverview()
    {
        if (_item is not { Type: CatalogItemTypes.Episode } item)
        {
            IsOverviewHidden = false;
            return;
        }
        // The page's episode decides for every description of its video, a row of several episodes' tabs too, and one
        // ask shows them all (the web's partsHidden): they are one video, watched and marked as one.
        bool protects = _revealedOverviewId != _contentId && Spoilers.HidesOverview(!IsWatched && EpisodeSpoilers.IsUnwatched(_watch));
        // The series' description standing in for the episode's gives nothing away.
        IsOverviewHidden = HasOverview && !_showsSeriesOverview && protects;
        // The Info dialog lists the episode's own description, whichever tab shows, one without a description too.
        bool infoHidden = !string.IsNullOrWhiteSpace(item.Overview) && protects;
        if (infoHidden != _infoOverviewHidden)
        {
            _infoOverviewHidden = infoHidden;
            InfoSections = DetailFacts.InfoSections(item, withOverview: !infoHidden);
        }
    }

    // Whatever thread the change came from, the page changes on its own.
    private void OnUiThread(Action action)
    {
        if (_dispatcher is null || _dispatcher.HasThreadAccess)
        {
            action();
        }
        else
        {
            _dispatcher.Post(action);
        }
    }

    private void OnSpoilersChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(EpisodeSpoilerSettings.Shown) or nameof(EpisodeSpoilerSettings.State))
        {
            OnUiThread(() =>
            {
                if (_isActive)
                {
                    ShowSpoilers();
                }
            });
        }
    }

    // The Play pill and the progress follow the viewer's state whatever the switches hide; the catalog's news alone (a scan)
    // changes neither. A change while the page marks watched is read once that is done.
    private void OnViewerStateChanged(object? sender, ViewerStateChangedEventArgs e) => OnUiThread(() =>
    {
        if (!_isActive || _isReportingOwnChange || e.IsCatalogOnly)
        {
            return;
        }
        if (_isChangingWatched || IsSuspended)
        {
            _watchStateStale = true;
            return;
        }
        ScheduleRefresh();
    });

    // Each change waits the delay again, so marking several cards in a row reads the lists once.
    private void ScheduleRefresh()
    {
        _refreshTimer?.Dispose();
        _refreshTimer = _time.CreateTimer(static page => ((ItemDetailViewModel)page!).OnRefreshDue(), this, RefreshDelay, Timeout.InfiniteTimeSpan);
    }

    private void OnRefreshDue() => OnUiThread(() =>
    {
        _refreshTimer?.Dispose();
        _refreshTimer = null;
        if (_isActive)
        {
            Refreshing = RefreshWatchStateAsync();
        }
    });

    // After the load, or the page's own watched change: what changed meanwhile.
    private void RefreshIfStale()
    {
        if (_watchStateStale && _isActive && !IsSuspended)
        {
            _watchStateStale = false;
            Refreshing = RefreshWatchStateAsync();
        }
    }

    // The page's own change is shown already; only the others' are read again.
    private void ReportOwnChange()
    {
        _isReportingOwnChange = true;
        try
        {
            _changes?.Report();
        }
        finally
        {
            _isReportingOwnChange = false;
        }
    }

    // A watched mark, a start or a stop: the item's own state (where Play resumes, a series' or season's next episode), a
    // season's episodes or a series' seasons, read again with the image sizes the page loaded with, so their stills stay
    // the ones shown; then the series' next airing. The reads count as one: if any fails, the page keeps what it shows and
    // stays stale, so a row never sits beside an older Play.
    private async Task RefreshWatchStateAsync()
    {
        // Read once the load is done, its sections too, so their older answers do not land over this one; once the page's
        // own watched mark is done, so a read begun under it cannot pass for newer; and once the player is gone, as Silo's
        // apps read their page after it: its stop is a change of its own, reported once it ended.
        if (!_isLoaded || _isChangingWatched || _changes?.IsPlaying == true)
        {
            _watchStateStale = true;
            return;
        }
        if (State != ItemDetailState.Ready || _item is not { } item || _serverBase is not { } server)
        {
            return;
        }
        _watchStateStale = false;
        _refresh?.Cancel();
        _refresh?.Dispose();
        var run = new CancellationTokenSource();
        _refresh = run;
        var cancellationToken = run.Token;
        int generation = _generation;
        int edits = _watchEdits;
        bool hadDetails = _hasDetails;
        var images = _imageParameters;
        try
        {
            // A season out of its series' list has its episodes alone; its own state comes with its details.
            var itemRead = !_hasDetails ? Task.FromResult<CatalogItemDetail?>(item with { UserData = _watch })
                : TryLoadAsync("watch state", () => _catalog.GetItemAsync(server, _contentId, images: images, cancellationToken: cancellationToken), cancellationToken);
            var listRead = _listsEpisodes ? ListEpisodesAsync(server, item, images, cancellationToken) : null;
            var seasonsRead = SeasonsToRefresh(server, item, images, cancellationToken);
            // All are awaited, so a cancelled one does not leave the others unobserved.
            await Task.WhenAll(new Task?[] { itemRead, listRead, seasonsRead }.OfType<Task>());
            var fresh = await itemRead;
            var list = listRead is null ? null : await listRead;
            var seasons = seasonsRead is null ? null : await seasonsRead;
            if (cancellationToken.IsCancellationRequested || generation != _generation)
            {
                return;
            }
            if (fresh is null || (listRead is not null && list is null) || (seasonsRead is not null && seasons is null))
            {
                // A read failed (and said so in the log): the next change reads it all again.
                _watchStateStale = true;
                return;
            }
            if (edits != _watchEdits || _isChangingWatched || hadDetails != _hasDetails)
            {
                // Older than the page's own change, or than the season's details its panel read: read again once that is done.
                _watchStateStale = true;
                if (!_isChangingWatched)
                {
                    RefreshIfStale();
                }
                return;
            }
            // Only what the viewer's state moves; the rest stays as the page read it. UserState keeps the first read on
            // purpose: the heart, the watchlist and the stars live outside _item and follow their own writes.
            // The season panel may have read the season's details meanwhile.
            _item = _item with { UserData = fresh.UserData, PlayContentId = fresh.PlayContentId, PlaySeasonNumber = fresh.PlaySeasonNumber };
            bool isAnotherCount = _watch != fresh.UserData;
            _watch = fresh.UserData;
            IsWatched = fresh.UserData?.Played ?? fresh.UserState?.Played ?? false;
            if (isAnotherCount)
            {
                // Its corner counts the episodes left.
                OnPropertyChanged(nameof(SeasonPoster));
            }
            if (list is not null)
            {
                PlaceAgainIfChanged(_episodes, list.Items, generation);
                _episodes = list.Items;
                ShowEpisodeCards();
            }
            if (seasons is not null)
            {
                SeasonList = seasons.Items;
            }
            ShowPlayAction();
            ShowBackdrop();
            ShowOverview();
            // The episodes read again are the ones the Download items offer and follow.
            ShowDownloads();
            if (_hasDetails)
            {
                StartNextAiring(server, generation, CancellationToken.None);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The page left, the page's own mark began, or a newer change is read instead.
        }
        finally
        {
            // Done: a mark that begins now has no read on its way to drop.
            if (ReferenceEquals(_refresh, run))
            {
                _refresh = null;
                run.Dispose();
            }
        }
    }

    // The page's own watched mark begins: a read on its way may hold the state from before it, so it is dropped and read
    // again once the mark is done.
    private void DropRefreshOnItsWay()
    {
        if (_refresh is { } run)
        {
            _refresh = null;
            run.Cancel();
            run.Dispose();
            _watchStateStale = true;
        }
    }

    // A series' seasons count its watched episodes and name the next one to play in each. Null when the item has none.
    private Task<SeasonCollection?>? SeasonsToRefresh(Uri server, CatalogItemDetail item, Api.Images.ImageParameters images, CancellationToken cancellationToken)
    {
        if (item.Type != CatalogItemTypes.Series || SeasonList is not { Count: > 0 })
        {
            return null;
        }
        string seriesId = _contentId;
        return TryLoadAsync("seasons", () => _catalog.ListSeasonsAsync(server, seriesId, images: images, cancellationToken: cancellationToken), cancellationToken);
    }
}
