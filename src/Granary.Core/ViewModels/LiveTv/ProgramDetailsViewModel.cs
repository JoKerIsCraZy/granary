using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Abstractions;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>
/// The details of what a channel shows (the web's <c>ProgramSheet.tsx</c>). They open with what the card knows; the channel's
/// own read then lists what follows, and they go on with the channel when the program ends. A program the library has no
/// overview for is read by itself, for its guide's description and who is in it.
/// </summary>
public sealed partial class ProgramDetailsViewModel : ObservableObject
{
    // The last minute and a half counts by the second; before that, minutes are enough.
    private static readonly TimeSpan SecondsFrom = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    private readonly IOnNowHost _host;
    private readonly LiveTvApi _api;
    private readonly TimeProvider _time;
    private readonly INavigationService _navigation;
    private readonly ILogger _logger;
    // The programs' own reads, by their ids: what one says does not change while the details are open.
    private readonly Dictionary<string, TvProgram> _own = new(StringComparer.Ordinal);
    private readonly HashSet<string> _asked = new(StringComparer.Ordinal);
    private TvOnNowItem _item;
    private TvSlot _slot;
    private DateTimeOffset _readAt = DateTimeOffset.MinValue;
    private bool _again;
    private CancellationTokenSource? _run;

    /// <param name="isFavorite">As the card shows it: a star just turned may still be on its way to the server.</param>
    internal ProgramDetailsViewModel(TvOnNowItem item, bool isFavorite, IOnNowHost host, LiveTvApi api, TimeProvider time, INavigationService navigation, ILogger logger)
    {
        _host = host;
        _api = api;
        _time = time;
        _navigation = navigation;
        _logger = logger;
        _item = item;
        _slot = item.Now ?? throw new ArgumentException("A channel that shows nothing has no details.", nameof(item));
        Channel = TvChannelLook.Of(item.Channel, host.Server);
        Artwork = TvArtworkLook.Of(Channel, _slot, host.Server);
        IsFavorite = isFavorite;
        Text = ProgramDetailsText.Of(item.Channel, _slot, host.Now, host.Zone);
        Show();
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WatchLabel), nameof(FavoriteLabel))]
    public partial TvChannelLook Channel { get; private set; }

    [ObservableProperty]
    public partial TvArtworkLook Artwork { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WatchText))]
    public partial ProgramDetailsText Text { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<TvFact> Facts { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUpNext))]
    public partial IReadOnlyList<TvUpNext> UpNext { get; private set; } = [];

    /// <summary>What it is about: the library's overview, else the guide's description.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAbout))]
    public partial string About { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCredits))]
    public partial IReadOnlyList<TvCreditLine> Credits { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FavoriteLabel))]
    public partial bool IsFavorite { get; private set; }

    /// <summary>The library's title behind the program; null when there is none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsInLibrary))]
    public partial string? LibraryItem { get; private set; }

    public bool IsInLibrary => LibraryItem is not null;

    public bool HasUpNext => UpNext.Count > 0;

    public bool HasAbout => About.Length > 0;

    public bool HasCredits => Credits.Count > 0;

    /// <summary>"Watch", or "Watch what's on now" for a program that is not on: its channel can be watched all the same.</summary>
    public string WatchText => AppText.Get(Text.IsOn ? "web.tv.detail.watch" : "web.tv.detail.watchNow");

    /// <summary>"Watch 12 Daily News".</summary>
    public string WatchLabel => AppText.Get("web.tv.channel.watch", ("channel", Channel.Label));

    public string FavoriteLabel =>
        AppText.Get(IsFavorite ? "web.tv.channel.removeFavorite" : "web.tv.channel.addFavorite", ("channel", Channel.Label));

    /// <summary>The loop that follows the channel, for tests.</summary>
    internal Task Following { get; private set; } = Task.CompletedTask;

    internal void Start()
    {
        Stop();
        _run = new CancellationTokenSource();
        Following = FollowAsync(_run.Token);
    }

    internal void Stop()
    {
        _run?.Cancel();
        _run = null;
    }

    /// <summary>The schedule may have changed: the channel is read again.</summary>
    internal void Refresh()
    {
        if (_run is not null)
        {
            _again = true;
            Start();
        }
    }

    internal void TurnFavorite(string channelId, bool favorite)
    {
        if (channelId == _item.Channel.Id)
        {
            IsFavorite = favorite;
        }
    }

    /// <summary>Counts on, and goes on to the program that began meanwhile.</summary>
    internal void Tick()
    {
        var playing = TvProgramTimes.PlayingAt(_item, _host.Now);
        // Between a program's end and the next answer the last one stays, without being said to be on.
        if (playing.Now is { Program.IsUnlisted: false } now)
        {
            _slot = now;
        }
        Show();
    }

    [RelayCommand]
    private Task ToggleFavoriteAsync() => _host.SetFavoriteAsync(_item.Channel.Id, !IsFavorite);

    [RelayCommand]
    private Task WatchAsync() => _host.WatchAsync(_item.Channel.Id);

    [RelayCommand]
    private void OpenInLibrary()
    {
        if (LibraryItem is { } item)
        {
            _navigation.NavigateTo(AppRoute.Item, item);
        }
    }

    // Reads the channel, then counts until what is known runs out: a run of short clips is walked by the clock.
    private async Task FollowAsync(CancellationToken token)
    {
        try
        {
            while (true)
            {
                if (NeedsRead())
                {
                    await ReadAsync(token);
                }
                var left = _slot.Program.EndAt - _host.Now;
                await Task.Delay(left > SecondsFrom ? Shorter(LiveTvViewModel.TickInterval, left - SecondsFrom + Second) : Second, _time, token);
                Tick();
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // Closed.
        }
    }

    private bool NeedsRead()
    {
        var since = _time.GetUtcNow() - _readAt;
        if (_again || _readAt == DateTimeOffset.MinValue)
        {
            return true;
        }
        var playing = TvProgramTimes.PlayingAt(_item, _host.Now);
        return since >= OnNowList.MinGap && (playing.Now is null || playing.Upcoming.Count == 0) || since >= OnNowList.IdleRefresh;
    }

    private async Task ReadAsync(CancellationToken token)
    {
        _again = false;
        _readAt = _time.GetUtcNow();
        try
        {
            var answer = await _host.ReadChannelAsync(_item.Channel.Id, isWide: false, token);
            token.ThrowIfCancellationRequested();
            if (answer.Items is [{ } item, ..])
            {
                _item = item;
                // One that names nothing on air is of the moment the program ended: the program shown stays.
                if (item.Now is { Program.IsUnlisted: false } now)
                {
                    _slot = now;
                }
                Channel = TvChannelLook.Of(item.Channel, _host.Server);
                if (!_host.IsSavingFavorite(item.Channel.Id))
                {
                    IsFavorite = item.Channel.Favorite;
                }
                Show();
            }
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex) && !token.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Could not read what a channel shows now");
        }
    }

    // Everything about the program the details are of now.
    private void Show()
    {
        Text = ProgramDetailsText.Of(_item.Channel, _slot, _host.Now, _host.Zone);
        Artwork = TvArtworkLook.Of(Channel, _slot, _host.Server);
        var facts = ProgramDetailsText.FactsOf(_slot, Text.IsOn);
        if (!facts.SequenceEqual(Facts))
        {
            Facts = facts;
        }
        var upcoming = ProgramDetailsText.UpNextOf(TvProgramTimes.PlayingAt(_item, _host.Now).Upcoming, _host.Zone);
        if (!upcoming.SequenceEqual(UpNext))
        {
            UpNext = upcoming;
        }
        LibraryItem = string.IsNullOrEmpty(_slot.Program.MediaItemId) ? null : _slot.Program.MediaItemId;
        ShowAbout();
    }

    private void ShowAbout()
    {
        string id = _slot.Program.Id;
        string overview = TvText.Overview(_slot.Summary?.Overview);
        var own = _own.GetValueOrDefault(id);
        About = overview.Length > 0 ? overview : (own?.Description ?? "").Trim();
        var credits = ProgramDetailsText.CreditsOf(own?.Credits);
        if (!credits.SequenceEqual(Credits))
        {
            Credits = credits;
        }
        if (overview.Length == 0 && own is null && _asked.Add(id))
        {
            _ = ReadOwnAsync(id);
        }
    }

    // One that is gone, or cannot be read, leaves the details without a description.
    private async Task ReadOwnAsync(string programId)
    {
        try
        {
            _own[programId] = await _api.GetProgramAsync(_host.Server, programId, CancellationToken.None);
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex))
        {
            _logger.LogInformation(ex, "Could not read a program of Live TV");
            return;
        }
        if (_slot.Program.Id == programId)
        {
            ShowAbout();
        }
    }

    private static TimeSpan Shorter(TimeSpan a, TimeSpan b) => a < b ? a : b;
}
