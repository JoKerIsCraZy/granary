using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api;
using Granary.Core.Api.Images;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Watch;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.LiveTv;

// What the channel shows and what follows, and the words there are instead of a picture. What is on is the tune's own answer;
// what follows is one small read of the channel, walked by the clock between reads.
public sealed partial class ChannelWatchViewModel
{
    /// <summary>A start that takes longer than this says so.</summary>
    internal static readonly TimeSpan LongStart = TimeSpan.FromSeconds(10);

    /// <summary>With little left of what follows, the channel is read again no sooner than this.</summary>
    private static readonly TimeSpan ReadAgainAfter = TimeSpan.FromMinutes(2);

    private TvOnNowItem? _onNow;
    private int _onNowReads;
    private DateTimeOffset _onNowAt;
    // The last read failed in a way that can pass.
    private bool _isOnNowMissing;

    private static ChannelCover Tuning => new(AppText.Get("web.tv.player.tuning"));

    /// <summary>The channel's own details; null while they are not known, which stops no picture.</summary>
    [ObservableProperty]
    public partial TvChannel? Channel { get; private set; }

    /// <summary>The channel as it is drawn; null with <see cref="Channel"/>.</summary>
    [ObservableProperty]
    public partial TvChannelLook? Look { get; private set; }

    /// <summary>What is on, and what follows it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Doing))]
    public partial ChannelHudText Hud { get; private set; } = ChannelHudText.Empty;

    /// <summary>The zone the times are in, "CET".</summary>
    [ObservableProperty]
    public partial string ZoneText { get; private set; } = "";

    /// <summary>"12 Daily News · The Evening Report", what the player is called by while it plays.</summary>
    [ObservableProperty]
    public partial string PlayerTitle { get; private set; } = "";

    /// <summary>"Now playing on 12 Daily News: The Evening Report", said as the channel or its program changes; empty before.</summary>
    [ObservableProperty]
    public partial string NowPlaying { get; private set; } = "";

    /// <summary>What stands in for the picture; null while there is one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPicture), nameof(Doing))]
    public partial ChannelCover? Cover { get; private set; }

    /// <summary>One line for the minimized player: the program, or in place of a picture what is waited for or wrong.</summary>
    public string Doing => Cover switch
    {
        null => Hud.Heading,
        { HasTitle: true, Title: var title } => title,
        { Status: var status } => status,
    };

    public bool HasPicture => Cover is null;

    /// <summary>"12 Daily News", or "Live" while its name is not known.</summary>
    private string ChannelName => Channel is { } channel ? TvText.ChannelName(channel) : AppText.Get("web.tv.title");

    // What the channel's tune says is on. Time no listing covers has no program to name.
    private TvProgram? Tuned => _tuner?.State switch
    {
        ChannelTune.OnAir onAir => onAir.Tune.Program,
        ChannelTune.Live { Program: { IsUnlisted: false } program } => program,
        _ => null,
    };

    // Little is left of what the channel said it would show, or it could not be asked. One that is gone answers the same again.
    private bool IsRunningOut => ChannelId.Length > 0 && Now - _onNowAt > ReadAgainAfter
        && (_onNow is null ? _isOnNowMissing : TvProgramTimes.PlayingAt(_onNow, _clock.Now).Upcoming.Count < 2);

    partial void OnChannelChanged(TvChannel? value)
    {
        Look = value is null ? null : TvChannelLook.Of(value, _server);
        HasFavorite = value is not null;
        IsFavorite = value?.Favorite == true;
        OnPropertyChanged(nameof(FavoriteLabel));
    }

    private bool Holds(string programId) => _onNow is { } item && SlotOf(item, programId) is not null;

    private static TvSlot? SlotOf(TvOnNowItem item, string programId) =>
        new[] { item.Now, item.Next }.Concat(item.Upcoming ?? []).FirstOrDefault(slot => slot?.Program.Id == programId);

    private async void ReadOnNow()
    {
        string channelId = ChannelId;
        int read = ++_onNowReads;
        _onNowAt = Now;
        _isOnNowMissing = false;
        try
        {
            var page = await _api.GetChannelOnNowAsync(_server, channelId, ImageParameters.None, _closing.Token);
            _clock.Note(page.ServerTime);
            if (read == _onNowReads && !_isClosed && page.Items is [var item, ..])
            {
                _onNow = item;
                Channel = Known(channelId) ?? Channel;
                Refresh();
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ProfileChangedException || LibraryErrors.IsExpected(ex))
        {
            // The channel plays without it: only what follows is not said.
            if (!_isClosed && ex is not SiloApiException { Status: 404 })
            {
                _isOnNowMissing |= read == _onNowReads;
                _logger.LogWarning(ex, "Could not read what follows on the channel");
            }
        }
    }

    // Everything on screen, as of now. Equal texts change nothing.
    private void Refresh()
    {
        if (_isClosed)
        {
            return;
        }
        var now = _clock.Now;
        var zone = _timeZone.Zone;
        var playing = TvProgramTimes.PlayingAt(_onNow, now);
        var tuned = Tuned;
        // While the channel is being tuned, what the guide has on it.
        var slot = tuned is null ? playing.Now is { Program.IsUnlisted: false } listed ? listed : null
            : _onNow is { } item && SlotOf(item, tuned.Id) is { } known ? known with { Program = tuned } : new TvSlot(tuned);
        var next = slot is null ? null
            : playing.Upcoming.FirstOrDefault(s => !s.Program.IsUnlisted && s.Program.StartAt >= slot.Program.EndAt);
        Hud = ChannelHudText.Of(slot, next, now, zone);
        ZoneText = zone.Abbreviation(slot?.Program.StartAt ?? now);
        PlayerTitle = slot is null ? ChannelName : AppText.Get("web.tv.player.title", ("channel", ChannelName), ("program", Hud.Heading));
        NowPlaying = tuned is null || Channel is null ? ""
            : AppText.Get("web.tv.player.nowPlaying", ("channel", ChannelName), ("program", Hud.Heading));
        HasChannels = _lineup is { HasChannels: true };
        CanGoUp = UpChannel is not null;
        CanGoDown = DownChannel is not null;
        var following = playing.Upcoming.Count > 0 && playing.Upcoming[0] is { Program.IsUnlisted: false } first
            ? new TvUpNext(TvText.UpcomingTime(first.Program.StartAt, now, zone), TvText.Heading(first)) : null;
        Cover = CoverNow(following);
        FollowLogo();
    }

    private ChannelCover? CoverNow(TvUpNext? following)
    {
        switch (_tuner?.State)
        {
            // Not said gone while the first channel may yet take over.
            case ChannelTune.NotFound when !_isRestored || (!_lineup!.IsReading && _lineup.First is null):
                return Card(LiveText.ChannelGone.Title, LiveText.ChannelGone.Detail);
            case ChannelTune.Live:
                return LiveCover();
            case ChannelTune.Unavailable { IsBetween: false }:
                return Card(AppText.Get("web.tv.player.nothingPlaying.title"), AppText.Get("web.tv.player.nothingPlaying.body")) with { Next = following };
            case ChannelTune.Unavailable:
                // The time says more than "soon".
                return Card(AppText.Get("web.tv.player.nothingPlaying.title"),
                    following is null ? AppText.Get("web.tv.player.nothingPlaying.between") : "") with { Next = following };
            case ChannelTune.Failed:
                return Card(AppText.Get("web.tv.player.unreachable.title"), AppText.Get("web.tv.player.unreachable.body")) with { IsBusy = true };
            case ChannelTune.OnAir when _failure is { IsPassing: true }:
                return Card(AppText.Get("web.tv.player.startFailed.title"), AppText.Get("web.tv.player.startFailed.retrying")) with { IsBusy = true };
            case ChannelTune.OnAir when _failure is { } failure:
                string later = AppText.Get("web.tv.player.startFailed.nextProgram");
                return Card(AppText.Get("web.tv.player.startFailed.title"), failure.Message.Length > 0 ? failure.Message + "\n" + later : later) with { Next = following };
            case ChannelTune.OnAir when _program is { HasPicture: true }:
                return null;
            default:
                return Tuning;
        }

        static ChannelCover Card(string title, string detail) => new(Title: title, Detail: detail, IsCard: true);
    }

    private ChannelCover? LiveCover()
    {
        var now = Now;
        switch (_sessions!.State)
        {
            case LiveWatch.Starting starting when starting.ChannelId == ChannelId:
                return new ChannelCover(AppText.Get(now - starting.Since >= LongStart ? "web.tv.live.starting.long" : "web.tv.live.cover.connecting"));
            case LiveWatch.Refused refused when refused.ChannelId == ChannelId:
                return ChannelCover.Of(LiveText.Of(refused.Refusal), now);
            case LiveWatch.Recovering recovering when recovering.ChannelId == ChannelId:
                return new ChannelCover(AppText.Get("web.tv.live.reconnecting"));
            case LiveWatch.Ended ended when ended.ChannelId == ChannelId:
                return ChannelCover.Of(LiveText.Of(ended.Reason), now);
            case LiveWatch.Playing playing when playing.ChannelId == ChannelId:
                return _live is { HasPicture: true } ? null
                    : new ChannelCover(AppText.Get(playing.Session.State == "reconnecting" ? "web.tv.live.reconnecting" : "web.tv.live.cover.loading"));
            default:
                return Tuning;
        }
    }
}
