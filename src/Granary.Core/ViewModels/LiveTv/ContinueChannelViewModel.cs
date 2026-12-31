using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>
/// The way back to the channel this PC watched last, above the lineup (the web's <c>components/tv/ContinueWatching.tsx</c>). The
/// channel need not be in the lists: one the profile hid still plays. So it is read by itself, and its programs are walked by
/// the clock between two reads (<c>hooks/useTVPlaying.ts</c>).
/// </summary>
public sealed partial class ContinueChannelViewModel : ObservableObject
{
    // However short the programs are, the channel is asked no more often than this.
    internal static readonly TimeSpan MinGap = TimeSpan.FromSeconds(5);

    // Nothing on and nothing to come: something may be scheduled at any time.
    internal static readonly TimeSpan NothingListed = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LongestRetry = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ShortestWait = TimeSpan.FromMilliseconds(50);

    private readonly IOnNowHost _host;
    private readonly LastTvChannel _last;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;
    private TvOnNowItem? _item;
    private CancellationTokenSource? _run;
    private int _failures;

    internal ContinueChannelViewModel(IOnNowHost host, LastTvChannel last, TimeProvider time, ILogger logger)
    {
        _host = host;
        _last = last;
        _time = time;
        _logger = logger;
    }

    /// <summary>The channel with what it shows now; null when there is none to go back to.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResumeLabel))]
    public partial OnNowCardViewModel? Card { get; private set; }

    /// <summary>What the program is about, by the library.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOverview))]
    public partial string Overview { get; private set; } = "";

    public bool HasOverview => Overview.Length > 0;

    /// <summary>"Resume 12 Daily News".</summary>
    public string ResumeLabel => Card is { } card ? AppText.Get("web.tv.lastTuned.resume", ("channel", card.Channel.Label)) : "";

    /// <summary>The loop that follows the channel, for tests.</summary>
    internal Task Following { get; private set; } = Task.CompletedTask;

    internal void Start()
    {
        Stop();
        _run = new CancellationTokenSource();
        _failures = 0;
        Following = FollowAsync(_run.Token);
    }

    internal void Stop()
    {
        _run?.Cancel();
        _run = null;
    }

    /// <summary>The schedule or the profile's channels may have changed: the channel is read again.</summary>
    internal void Refresh()
    {
        if (_run is not null)
        {
            Start();
        }
    }

    /// <summary>Nothing to go back to: another profile's page begins, or the channel is gone.</summary>
    internal void Forget()
    {
        _item = null;
        Card = null;
        Overview = "";
    }

    /// <summary>Counts on, and goes on to the program that began meanwhile.</summary>
    internal void Tick()
    {
        if (_item is not { } item)
        {
            return;
        }
        var playing = TvProgramTimes.PlayingAt(item, _host.Now);
        var shown = item with { Now = playing.Now, Next = playing.Upcoming.Count > 0 ? playing.Upcoming[0] : null, Upcoming = playing.Upcoming };
        if (Card is { } card && card.Item.Channel.Id == item.Channel.Id)
        {
            card.Update(shown);
            OnPropertyChanged(nameof(ResumeLabel));
        }
        else
        {
            Card = new OnNowCardViewModel(shown, _host);
        }
        Overview = Card.Text.HasProgram ? TvText.Overview(shown.Now?.Summary?.Overview) : "";
    }

    private async Task FollowAsync(CancellationToken token)
    {
        try
        {
            string? channelId = await _last.ReadAsync(token);
            token.ThrowIfCancellationRequested();
            if (_item?.Channel.Id != channelId)
            {
                Forget();
            }
            while (channelId is not null)
            {
                if (await ReadAsync(channelId, token) is not { } due)
                {
                    return;
                }
                await WalkUntilAsync(due, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The page went off screen, or the channel is read anew.
        }
    }

    // Shows each program as it begins, until the channel is to be read again.
    private async Task WalkUntilAsync(DateTimeOffset due, CancellationToken token)
    {
        while (due - _time.GetUtcNow() is { Ticks: > 0 } left)
        {
            var now = _host.Now;
            var wait = TvProgramTimes.NextPlayingChange(_item, now) is { } change && change - now < left ? change - now : left;
            await Task.Delay(wait > ShortestWait ? wait : ShortestWait, _time, token);
            Tick();
        }
    }

    // When to read again, by this PC's clock; null for never, until the lineup changes.
    private async Task<DateTimeOffset?> ReadAsync(string channelId, CancellationToken token)
    {
        try
        {
            var answer = await _host.ReadChannelAsync(channelId, isWide: true, token);
            token.ThrowIfCancellationRequested();
            _failures = 0;
            if (answer.Items is not [var item, ..])
            {
                Forget();
                return null;
            }
            _item = item;
            Tick();
            return DueOf(item);
        }
        catch (Exception ex) when (!token.IsCancellationRequested && (LibraryErrors.IsExpected(ex) || ex is ProfileChangedException))
        {
            if (ex is SiloApiException { Status: 404 } or ProfileChangedException || LiveTvFeature.IsDisabled(ex))
            {
                // Not one of the profile's channels any more.
                Forget();
                return null;
            }
            _logger.LogWarning(ex, "Could not read what the last channel shows now");
            var wait = FirstRetry * (1 << Math.Min(_failures++, 4));
            return _time.GetUtcNow() + (wait < LongestRetry ? wait : LongestRetry);
        }
    }

    // As its last listed program starts, nothing is known to follow.
    private DateTimeOffset DueOf(TvOnNowItem item)
    {
        var now = _time.GetUtcNow();
        var last = item.Upcoming is { Count: > 0 } upcoming ? upcoming[^1] : item.Next;
        if ((last?.Program.StartAt ?? item.Now?.Program.EndAt) is not { } runsOut)
        {
            return now + NothingListed;
        }
        var due = _host.ToLocal(runsOut) + OnNowList.Slack;
        due = due > now + MinGap ? due : now + MinGap;
        return due < now + OnNowList.IdleRefresh ? due : now + OnNowList.IdleRefresh;
    }
}
