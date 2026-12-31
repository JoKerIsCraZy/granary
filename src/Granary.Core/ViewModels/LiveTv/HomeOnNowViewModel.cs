using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Images;
using Granary.Core.Api.LiveTv;
using Granary.Core.Artwork;
using Granary.Core.Auth;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Watch;
using Granary.Core.Servers;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>
/// Home's rows of what Live TV has on now (the web's <c>useHomeOnNowRows.ts</c>), which the administrator or the profile put there
/// (Settings → Home Screen). They are read only for a profile that has Live TV, beside Home's own rows and without holding those
/// up. Until they are known, the places where cards stood last time are held, so that what follows does not move when they come.
/// </summary>
public sealed partial class HomeOnNowViewModel : ObservableObject, IOnNowHost
{
    /// <summary>Rows read this long ago are read again on the way back to Home.</summary>
    internal static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(1);

    private readonly ISessionManager _session;
    private readonly LiveTvApi _api;
    private readonly LiveTvFeature _feature;
    private readonly LiveTvChanges _changes;
    private readonly LiveTvClock _clock;
    private readonly LiveTvTimeZone _timeZone;
    private readonly LiveTvChoices _choices;
    private readonly ChannelOpener _opener;
    private readonly ImageParameterCache _images;
    private readonly INavigationService _navigation;
    private readonly TimeProvider _time;
    private readonly ILogger<HomeOnNowViewModel> _logger;
    private readonly HashSet<((string? ServerId, string? ProfileId) Of, string ChannelId)> _savingFavorites = [];
    private readonly SavedStars _stars = new();
    private CancellationTokenSource _run = new();
    private CancellationTokenSource? _ticking;
    private (string? ServerId, string? ProfileId)? _shownFor;
    private DateTimeOffset? _readAt;
    private ServerEntry? _server;
    private string? _revision;
    // The changes there had been when Home went off screen (LiveTvChanges.Count).
    private int _heard;

    public HomeOnNowViewModel(ISessionManager session, LiveTvApi api, LiveTvFeature feature, LiveTvChanges changes, LiveTvClock clock, LiveTvTimeZone timeZone,
        LiveTvChoices choices, ChannelOpener opener, ImageParameterCache images, INavigationService navigation, TimeProvider time, ILogger<HomeOnNowViewModel> logger)
    {
        _session = session;
        _api = api;
        _feature = feature;
        _changes = changes;
        _clock = clock;
        _timeZone = timeZone;
        _choices = choices;
        _opener = opener;
        _images = images;
        _navigation = navigation;
        _time = time;
        _logger = logger;
    }

    /// <summary>The rows in the server's order, or their places while they are not known.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<HomeOnNowRowViewModel> Rows { get; private set; } = [];

    /// <summary>Whether Home has any is not known yet.</summary>
    [ObservableProperty]
    public partial bool IsPending { get; private set; }

    /// <summary>A star that could not be saved; empty otherwise.</summary>
    [ObservableProperty]
    public partial string Notice { get; private set; } = "";

    /// <summary>The read in flight, for tests.</summary>
    internal Task Loading { get; private set; } = Task.CompletedTask;

    Uri IOnNowHost.Server => _server!.BaseUri;

    public DateTimeOffset Now => _clock.Now;

    public TvZone Zone => _timeZone.Zone;

    // A row is read again with every change of the lineup, so none is held against a revision.
    string? IOnNowHost.LineupRevision => null;

    bool IOnNowHost.HasDetails => false;

    DateTimeOffset IOnNowHost.ToLocal(DateTimeOffset serverTime) => serverTime - _clock.Offset;

    bool IOnNowHost.IsSavingFavorite(string channelId) => _savingFavorites.Contains((Key(), channelId));

    /// <summary>Home comes on screen: its rows catch up.</summary>
    public void Activate()
    {
        Deactivate();
        if (_changes.Count != _heard && _shownFor == Key() && _readAt is not null)
        {
            // Home heard of none of them: a star turned on Live TV, say, or a collection that is gone and its row with it.
            InvalidateAll();
            Reload();
        }
        _changes.Changed += OnChanged;
        _feature.PropertyChanged += OnFeatureChanged;
        _timeZone.PropertyChanged += OnZoneChanged;
        _ticking = new CancellationTokenSource();
        foreach (var list in Lists())
        {
            list.SetActive(true);
        }
        Tick();
        _ = TickAsync(_ticking.Token);
    }

    /// <summary>Home goes off screen: nothing more is read until it is back.</summary>
    public void Deactivate()
    {
        if (_ticking is not null)
        {
            _heard = _changes.Count;
        }
        _changes.Changed -= OnChanged;
        _feature.PropertyChanged -= OnFeatureChanged;
        _timeZone.PropertyChanged -= OnZoneChanged;
        _ticking?.Cancel();
        _ticking = null;
        foreach (var list in Lists())
        {
            list.SetActive(false);
        }
    }

    /// <summary>Reads which rows Home has: another profile came, or Home itself is read again.</summary>
    public void Reload() => Loading = LoadAsync();

    /// <summary>The way back to Home: which rows it has is read again after a while.</summary>
    public void ReloadIfStale()
    {
        if (_shownFor != Key() || (Loading.IsCompleted && (_readAt is not { } readAt || _time.GetUtcNow() - readAt >= StaleAfter)))
        {
            Reload();
        }
    }

    internal OnNowList NewList(TvFilter filter, int cards)
    {
        var list = new OnNowList(this, filter, cards, maxPages: 1, _time, _logger);
        list.SetActive(_ticking is not null);
        return list;
    }

    internal void SeeAll(TvFilter filter) =>
        _navigation.NavigateTo(AppRoute.LiveTv, new LiveTvOnNowRouteParameter(filter.FavoritesOnly, filter.CollectionId, filter.Group));

    /// <summary>A row's channels were read: its place is held next time when it has cards.</summary>
    internal void Note(HomeOnNowRowViewModel row, bool hasCards)
    {
        var others = Held().Where(place => place.Id != row.Id);
        Hold(hasCards ? [.. others, new HomeOnNowPlace(row.Id, row.After)] : [.. others]);
    }

    private async Task LoadAsync()
    {
        _run.Cancel();
        _run = new CancellationTokenSource();
        var token = _run.Token;
        if (_session is not { State: SessionState.Ready, ActiveServer: { } server, ProfileId: not null })
        {
            _shownFor = null;
            IsPending = false;
            Show([]);
            return;
        }
        _server = server;
        if (_shownFor != Key())
        {
            _shownFor = Key();
            _readAt = null;
            _revision = null;
            Notice = "";
            Show([]);
            IsPending = true;
            Rows = [.. Held().Select(place => new HomeOnNowRowViewModel(this, place, isHeld: true))];
        }
        try
        {
            await _feature.RefreshAsync(cancellationToken: CancellationToken.None);
            if (token.IsCancellationRequested)
            {
                return;
            }
            if (!_feature.IsKnown)
            {
                GiveUp();
                return;
            }
            if (_feature is not { IsAvailable: true, Capabilities.HomeRows: true })
            {
                Take([]);
                return;
            }
            _ = _timeZone.RefreshAsync(CancellationToken.None);
            var rows = await _api.ListHomeRowsAsync(server.BaseUri, token);
            if (!token.IsCancellationRequested)
            {
                Take(rows.Items);
            }
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex))
        {
            if (token.IsCancellationRequested)
            {
                return;
            }
            _logger.LogWarning(ex, "Could not read the On Now rows of Home");
            AskAgainIfDisabled(ex);
            GiveUp();
        }
    }

    // What was read before stays; places nobody can fill go. They are asked for again on the way back to Home.
    private void GiveUp()
    {
        IsPending = false;
        if (Rows.Any(row => row.List is null))
        {
            Show([]);
        }
    }

    private void Take(IReadOnlyList<TvHomeRow> items)
    {
        var held = Held();
        var shown = Rows.ToDictionary(row => row.Id, StringComparer.Ordinal);
        var next = new List<HomeOnNowRowViewModel>();
        foreach (var item in items.DistinctBy(item => item.Id))
        {
            var row = shown.GetValueOrDefault(item.Id)
                ?? new HomeOnNowRowViewModel(this, new HomeOnNowPlace(item.Id, item.After), held.Any(place => place.Id == item.Id));
            row.Take(item);
            next.Add(row);
        }
        Hold([.. next.Where(row => held.Any(place => place.Id == row.Id)).Select(row => new HomeOnNowPlace(row.Id, row.After))]);
        _readAt = _time.GetUtcNow();
        IsPending = false;
        Show(next);
    }

    private void Show(IReadOnlyList<HomeOnNowRowViewModel> rows)
    {
        foreach (var gone in Rows.Except(rows))
        {
            gone.Close();
        }
        // Also when the same rows stand elsewhere now, which only they know.
        Rows = [.. rows];
    }

    // The file is anyone's to write in.
    private List<HomeOnNowPlace> Held() => [.. (_choices.Current.HomePlaces ?? []).Where(place => place?.Id is not null)];

    private void Hold(IReadOnlyList<HomeOnNowPlace> places)
    {
        if (!places.SequenceEqual(Held()))
        {
            _choices.Remember(choice => choice with { HomePlaces = places.Count == 0 ? null : places });
        }
    }

    async Task<TvOnNowPage> IOnNowHost.ReadAsync(TvFilter filter, int offset, int limit, CancellationToken cancellationToken)
    {
        int saved = _stars.Count;
        var server = _server!;
        try
        {
            var images = await _images.GetAsync(server, LiveTvViewModel.CardSizes, cancellationToken);
            var page = await _api.ListOnNowAsync(server.BaseUri, filter, offset, limit, images, cancellationToken);
            if (server.Id == _session.ActiveServer?.Id)
            {
                _clock.Note(page.ServerTime);
                _revision = page.LineupRevision;
            }
            return page with { Items = [.. page.Items.Select(item => item with { Channel = _stars.On(item.Channel, saved) })] };
        }
        catch (SiloApiException ex) when (ex.Status == 404 || LiveTvFeature.IsDisabled(ex))
        {
            // A collection the profile does not see, or Live TV switched off since: a row without channels, which is not drawn.
            AskAgainIfDisabled(ex);
            return new TvOnNowPage([], default);
        }
    }

    // Only the details read a channel by itself, and Home's cards have none.
    Task<TvOnNowPage> IOnNowHost.ReadChannelAsync(string channelId, bool isWide, CancellationToken cancellationToken) => throw new NotSupportedException();

    void IOnNowHost.ShowDetails(OnNowCardViewModel card)
    {
    }

    void IOnNowHost.ShowInGuide(string channelId, DateTimeOffset at) => _navigation.NavigateTo(AppRoute.LiveTv, new LiveTvGuideRouteParameter(channelId, at));

    Task IOnNowHost.WatchAsync(string channelId) => _opener.OpenAsync(channelId);

    // The star turns at once, on every card of the channel, and turns back if the server refuses.
    async Task IOnNowHost.SetFavoriteAsync(string channelId, bool favorite)
    {
        var key = Key();
        if (_server is not { } server || _session.ProfileId is not { } profile || !_savingFavorites.Add((key, channelId)))
        {
            return;
        }
        Notice = "";
        Turn(channelId, favorite);
        try
        {
            await _api.SetFavoriteAsync(server.BaseUri, channelId, favorite, profile);
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex) || ex is ProfileChangedException)
        {
            _logger.LogWarning(ex, "Could not change a favorite channel");
            AskAgainIfDisabled(ex);
            if (Key() == key)
            {
                Turn(channelId, !favorite);
                Notice = BrowseFailureText.Describe(ex, AppText.Get("web.tv.favorite.saveFailed"));
            }
            return;
        }
        finally
        {
            _savingFavorites.Remove((key, channelId));
        }
        if (Key() == key)
        {
            _stars.Note(channelId, favorite);
            _changes.NoteOwn();
            Turn(channelId, favorite);
            // A row of favorites gains the channel, or loses it.
            InvalidateAll();
        }
    }

    private void Turn(string channelId, bool favorite)
    {
        foreach (var card in Lists().SelectMany(list => list.CardsOf(channelId)))
        {
            card.IsFavorite = favorite;
        }
    }

    private void AskAgainIfDisabled(Exception exception)
    {
        if (LiveTvFeature.IsDisabled(exception))
        {
            _ = _feature.RefreshAsync(force: true, CancellationToken.None);
        }
    }

    private void OnChanged(object? sender, LiveTvChange change)
    {
        if (_shownFor != Key() || _readAt is null)
        {
            return;
        }
        bool isLineup = change.LineupRevision is null || change.LineupRevision != _revision;
        if (isLineup || change.IsSchedule)
        {
            InvalidateAll();
        }
        if (isLineup)
        {
            // A collection may have come or gone, and its row with it.
            Reload();
        }
    }

    private void OnFeatureChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        // The read under way takes what it found itself.
        if (e.PropertyName == nameof(LiveTvFeature.IsAvailable) && _shownFor == Key() && !IsPending)
        {
            Reload();
        }
    }

    private void OnZoneChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LiveTvTimeZone.Zone))
        {
            Tick();
        }
    }

    private async Task TickAsync(CancellationToken token)
    {
        try
        {
            while (true)
            {
                await Task.Delay(LiveTvViewModel.TickInterval, _time, token);
                Tick();
            }
        }
        catch (OperationCanceledException)
        {
            // Home went off screen.
        }
    }

    private void Tick()
    {
        foreach (var list in Lists())
        {
            list.Tick();
        }
    }

    private void InvalidateAll()
    {
        foreach (var list in Lists())
        {
            list.Invalidate();
        }
    }

    private IEnumerable<OnNowList> Lists() => Rows.Select(row => row.List).OfType<OnNowList>();

    private (string? ServerId, string? ProfileId) Key() => (_session.ActiveServer?.Id, _session.ProfileId);
}
