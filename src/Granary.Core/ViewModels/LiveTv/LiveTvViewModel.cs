using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Abstractions;
using Granary.Core.Api.Images;
using Granary.Core.Api.LiveTv;
using Granary.Core.Auth;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Watch;
using Granary.Core.Servers;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>
/// Live TV's page, as Silo's web shows it (<c>pages/tv/LiveTV.tsx</c> and <c>OnNowView.tsx</c>): the guide with every channel's
/// schedule, or what every channel of the profile shows now, as cards, as shelves by collection or as a dense list; with a search,
/// favorites, the program type and the collections and groups to narrow both by. This part holds the page's state, its clock and its
/// header; the filters, the lists, the guide and the viewer's marks are in the other parts.
/// </summary>
public sealed partial class LiveTvViewModel : ObservableObject, IOnNowHost
{
    /// <summary>How often the times on the page move on.</summary>
    internal static readonly TimeSpan TickInterval = TimeSpan.FromSeconds(20);

    // A card's picture at 200 %, the poster that stands in for it whole, and a logo.
    internal static readonly ImageSizes CardSizes = new(Poster: 240, Backdrop: 640, Logo: 300);

    // The channel to go back to has a picture over more than half the page.
    private static readonly ImageSizes WideSizes = CardSizes with { Backdrop = 1280 };

    private readonly ISessionManager _session;
    private readonly LiveTvApi _api;
    private readonly LiveTvFeature _feature;
    private readonly LiveTvChanges _changes;
    private readonly LiveTvClock _clock;
    private readonly LiveTvTimeZone _timeZone;
    private readonly LiveTvChoices _choices;
    private readonly LastTvChannel _last;
    private readonly ChannelOpener _opener;
    private readonly ImageParameterCache _images;
    private readonly INavigationService _navigation;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _time;
    private readonly ILogger<LiveTvViewModel> _logger;
    private (string? ServerId, string? ProfileId)? _shownFor;
    private ServerEntry? _server;
    private CancellationTokenSource _run = new();
    private CancellationTokenSource? _ticking;
    // The changes there had been when the page went off screen (LiveTvChanges.Count).
    private int _heard;

    public LiveTvViewModel(ISessionManager session, LiveTvApi api, LiveTvFeature feature, LiveTvChanges changes, LiveTvClock clock,
        LiveTvTimeZone timeZone, LiveTvChoices choices, LastTvChannel last, ChannelOpener opener, ImageParameterCache images,
        INavigationService navigation, IUiDispatcher dispatcher, TimeProvider time, ILogger<LiveTvViewModel> logger)
    {
        _session = session;
        _api = api;
        _feature = feature;
        _changes = changes;
        _clock = clock;
        _timeZone = timeZone;
        _choices = choices;
        _last = last;
        _opener = opener;
        _images = images;
        _navigation = navigation;
        _dispatcher = dispatcher;
        _time = time;
        _logger = logger;
        Continue = new ContinueChannelViewModel(this, last, time, logger);
        Continue.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ContinueChannelViewModel.Card))
            {
                ShowContinue();
            }
        };
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoading), nameof(IsUnavailable), nameof(HasError), nameof(IsEmpty), nameof(IsReady), nameof(ShowsControls))]
    public partial LibraryLoadState State { get; private set; }

    /// <summary>Why the page could not be read; Try again asks again.</summary>
    [ObservableProperty]
    public partial string Message { get; private set; } = "";

    public bool IsLoading => State is LibraryLoadState.Idle or LibraryLoadState.Loading;

    /// <summary>The server's TV is off, or the profile has no channels.</summary>
    public bool IsUnavailable => State == LibraryLoadState.Unavailable;

    public bool HasError => State == LibraryLoadState.Error;

    public bool IsEmpty => State == LibraryLoadState.Empty;

    public bool IsReady => State == LibraryLoadState.Ready;

    /// <summary>The search, the filters and the layouts: with whatever they lead to, but not without Live TV.</summary>
    public bool ShowsControls => _feature.IsAvailable && !IsUnavailable;

    /// <summary>"Thursday, December 31 · 2:14 PM", in the page's time zone.</summary>
    [ObservableProperty]
    public partial string DayAndTime { get; private set; } = "";

    /// <summary>" · 120 channels" after it; empty until they are counted.</summary>
    [ObservableProperty]
    public partial string ChannelCountText { get; private set; } = "";

    /// <summary>The page's time zone in a few letters, "CET".</summary>
    [ObservableProperty]
    public partial string ZoneText { get; private set; } = "";

    /// <summary>"Time zone: Central European Time", what its button is called.</summary>
    [ObservableProperty]
    public partial string ZoneLabel { get; private set; } = "";

    /// <summary>The channel this PC watched last, above the lineup.</summary>
    public ContinueChannelViewModel Continue { get; }

    /// <summary>There is a channel to go back to, and the page is not looking for another.</summary>
    [ObservableProperty]
    public partial bool ShowsContinue { get; private set; }

    /// <summary>The details of a program, beside the page; null while they are closed.</summary>
    [ObservableProperty]
    public partial ProgramDetailsViewModel? Details { get; private set; }

    private bool IsOnScreen => _ticking is not null;

    /// <summary>The load the page started, for tests.</summary>
    internal Task Loading { get; private set; } = Task.CompletedTask;

    Uri IOnNowHost.Server => _server!.BaseUri;

    /// <summary>Now, by the server's clock.</summary>
    public DateTimeOffset Now => _clock.Now;

    public TvZone Zone => _timeZone.Zone;

    DateTimeOffset IOnNowHost.ToLocal(DateTimeOffset serverTime) => serverTime - _clock.Offset;

    /// <summary>
    /// The page comes on screen. What the profile was looking at stays, and catches up; another profile's page starts from how
    /// that profile left it.
    /// </summary>
    public Task ActivateAsync()
    {
        Deactivate();
        bool missed = _changes.Count != _heard;
        _changes.Changed += OnChanged;
        _feature.PropertyChanged += OnFeatureChanged;
        _timeZone.PropertyChanged += OnZoneChanged;
        _last.Changed += OnLastChannelChanged;
        _ticking = new CancellationTokenSource();
        ShowClock();
        if (_shownFor == Key() && _feature.IsAvailable && State is LibraryLoadState.Ready or LibraryLoadState.Empty)
        {
            if (missed)
            {
                InvalidateAll();
            }
            // Also what was asked for while the page was away: the guide at a program.
            Arrange();
            foreach (var list in Lists())
            {
                list.SetActive(true);
                list.Tick();
            }
            Details?.Start();
            // It may have been another channel that was watched meanwhile.
            Continue.Tick();
            FollowLastChannel();
            Loading = ReadLineupAsync(_run.Token);
        }
        else
        {
            Loading = LoadAsync(force: false);
        }
        _ = TickAsync(_ticking.Token);
        return Loading;
    }

    /// <summary>The page goes off screen: nothing more is read until it is back.</summary>
    public void Deactivate()
    {
        if (IsOnScreen)
        {
            _heard = _changes.Count;
        }
        _changes.Changed -= OnChanged;
        _feature.PropertyChanged -= OnFeatureChanged;
        _timeZone.PropertyChanged -= OnZoneChanged;
        _last.Changed -= OnLastChannelChanged;
        _ticking?.Cancel();
        _ticking = null;
        Details?.Stop();
        Continue.Stop();
        foreach (var list in Lists())
        {
            list.SetActive(false);
        }
        Guide?.SetActive(false);
    }

    /// <summary>Asks again for whatever failed.</summary>
    [RelayCommand]
    private Task RetryAsync()
    {
        if (IsFullGuide && Guide is { State: LibraryLoadState.Error } guide && _feature.IsAvailable)
        {
            guide.Retry();
            return Task.CompletedTask;
        }
        return Loading = List is { HasError: true } list && _feature.IsAvailable ? list.RetryCommand.ExecuteAsync(null) : LoadAsync(force: true);
    }

    [RelayCommand]
    private void CloseDetails()
    {
        Details?.Stop();
        Details = null;
    }

    bool IOnNowHost.HasDetails => true;

    void IOnNowHost.ShowDetails(OnNowCardViewModel card)
    {
        Details?.Stop();
        var details = new ProgramDetailsViewModel(card.Item, card.IsFavorite, this, _api, _time, _navigation, _logger);
        Details = details;
        details.Start();
    }

    // The details do not wait on the page for the viewer's return; closed first, the focus is back on their card when it is noted.
    // The card at the mouse is above everything in the window, the player too.
    Task IOnNowHost.WatchAsync(string channelId) => _opener.OpenAsync(channelId, () =>
    {
        CloseDetails();
        Guide?.Hover.Pressed();
    });

    async Task<TvOnNowPage> IOnNowHost.ReadAsync(TvFilter filter, int offset, int limit, CancellationToken cancellationToken)
    {
        var (asked, saved) = (_lineupStamp, _stars.Count);
        var server = _server!;
        var images = await _images.GetAsync(server, CardSizes, cancellationToken);
        return Noted(await WatchedAsync(_api.ListOnNowAsync(server.BaseUri, filter, offset, limit, images, cancellationToken)), server, asked, saved);
    }

    async Task<TvOnNowPage> IOnNowHost.ReadChannelAsync(string channelId, bool isWide, CancellationToken cancellationToken)
    {
        var (asked, saved) = (_lineupStamp, _stars.Count);
        var server = _server!;
        var images = await _images.GetAsync(server, isWide ? WideSizes : CardSizes, cancellationToken);
        return Noted(await WatchedAsync(_api.GetChannelOnNowAsync(server.BaseUri, channelId, images, cancellationToken)), server, asked, saved);
    }

    private TvOnNowPage Noted(TvOnNowPage page, ServerEntry server, int asked, int saved)
    {
        NoteAnswer(server, page.ServerTime, page.LineupRevision, asked);
        return page with { Items = [.. page.Items.Select(item => item with { Channel = _stars.On(item.Channel, saved) })] };
    }

    private void NoteAnswer(ServerEntry server, DateTimeOffset serverTime, string? revision, int asked)
    {
        // A late answer of a server the viewer left says nothing of this one's clock.
        if (server.Id == _session.ActiveServer?.Id)
        {
            _clock.Note(serverTime);
        }
        NoteRevision(revision, asked);
    }

    // Reads whether there is Live TV, then the profile's channels, starting from how the profile left the page.
    private async Task LoadAsync(bool force)
    {
        _run.Cancel();
        _run = new CancellationTokenSource();
        var token = _run.Token;
        CloseDetails();
        CloseAll();
        ForgetLineup();
        Continue.Stop();
        Message = "";
        if (_session is not { State: SessionState.Ready, ActiveServer: { } server, ProfileId: not null })
        {
            _shownFor = null;
            Continue.Forget();
            State = LibraryLoadState.Idle;
            return;
        }
        _server = server;
        if (_shownFor != Key())
        {
            _shownFor = Key();
            Continue.Forget();
            // What the last profile was told, and could undo, was its own.
            ShowNotice("");
            RestoreChoices();
        }
        State = LibraryLoadState.Loading;
        await _feature.RefreshAsync(force, CancellationToken.None);
        // A page that went off screen meanwhile loads when it is back (ActivateAsync).
        if (token.IsCancellationRequested || !IsOnScreen)
        {
            return;
        }
        if (!_feature.IsKnown)
        {
            Message = LibraryErrors.Unreachable;
            State = LibraryLoadState.Error;
            return;
        }
        if (!_feature.IsAvailable)
        {
            State = LibraryLoadState.Unavailable;
            return;
        }
        OnPropertyChanged(nameof(ShowsControls));
        _ = _timeZone.RefreshAsync(token);
        FollowLastChannel();
        // With a filter, or a layout the profile picked, the channels need not wait for what the header counts.
        Arrange();
        await ReadLineupAsync(token);
    }

    // The server turned a read down because its TV was switched off since: the page says so once the capability is read again.
    private async Task<T> WatchedAsync<T>(Task<T> read)
    {
        try
        {
            return await read;
        }
        catch (Exception ex) when (LiveTvFeature.IsDisabled(ex))
        {
            _ = _feature.RefreshAsync(force: true, CancellationToken.None);
            throw;
        }
    }

    private void OnFeatureChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(LiveTvFeature.IsAvailable) || _shownFor != Key())
        {
            return;
        }
        if (_feature.IsAvailable && State == LibraryLoadState.Unavailable)
        {
            Loading = LoadAsync(force: false);
        }
        else if (!_feature.IsAvailable && _feature.IsKnown && State != LibraryLoadState.Loading)
        {
            CloseDetails();
            CloseAll();
            Continue.Stop();
            State = LibraryLoadState.Unavailable;
        }
    }

    private void OnChanged(object? sender, LiveTvChange change)
    {
        if (_shownFor != Key() || !_feature.IsAvailable)
        {
            return;
        }
        if (change.IsSchedule || change.LineupRevision is null)
        {
            InvalidateAll();
        }
        if (string.IsNullOrEmpty(change.LineupRevision))
        {
            _ = ReloadLineupAsync();
        }
        else
        {
            // The server says it outright: it is taken as it comes, also while the first answers of a visit are still on their way.
            NoteRevision(change.LineupRevision, _lineupStamp, isChange: true);
        }
    }

    // What was read may be out of date. While the page is away nothing is read for it yet.
    private void InvalidateAll()
    {
        foreach (var list in Lists())
        {
            list.Invalidate();
        }
        Guide?.Invalidate();
        Details?.Refresh();
        Continue.Refresh();
    }

    private void OnZoneChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LiveTvTimeZone.Zone))
        {
            Tick();
        }
    }

    // The player lies over the page, which stays: it shows the new channel when the viewer comes back.
    private void OnLastChannelChanged(object? sender, EventArgs e)
    {
        Continue.Refresh();
        Guide?.ReadLastChannel();
    }

    private async Task TickAsync(CancellationToken token)
    {
        try
        {
            while (true)
            {
                await Task.Delay(TickInterval, _time, token);
                Tick();
            }
        }
        catch (OperationCanceledException)
        {
            // The page went off screen.
        }
    }

    private void Tick()
    {
        ShowClock();
        foreach (var list in Lists())
        {
            list.Tick();
        }
        if (IsFullGuide)
        {
            Guide?.Tick();
        }
        Details?.Tick();
        Continue.Tick();
    }

    partial void OnStateChanged(LibraryLoadState value) => ShowContinue();

    // The web shows it with the lists, not while it searches them (OnNowView.tsx), and not in the guide, which opens at that channel.
    private void ShowContinue() =>
        ShowsContinue = View == LiveTvView.OnNow && Continue.Card is not null && !IsSearching && State is LibraryLoadState.Ready or LibraryLoadState.Empty;

    // Read only where it is shown.
    private void FollowLastChannel()
    {
        if (View == LiveTvView.OnNow && IsOnScreen)
        {
            Continue.Start();
        }
        else
        {
            Continue.Stop();
        }
    }

    private void ShowClock()
    {
        var now = Now;
        DayAndTime = Zone.Day(now) + TvText.Separator + Zone.Time(now);
        ZoneText = Zone.Abbreviation(now);
        ZoneLabel = AppText.Get("web.tv.timeZone.button", ("zone", Zone.Name(now)));
    }

    private (string? ServerId, string? ProfileId) Key() => (_session.ActiveServer?.Id, _session.ProfileId);
}
