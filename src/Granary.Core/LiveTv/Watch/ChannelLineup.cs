using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.LiveTv;
using Granary.Core.ViewModels;

namespace Granary.Core.LiveTv.Watch;

/// <summary>
/// Where channel up and down go from a channel (the web's <c>hooks/useChannelLineup.ts</c>). It reads a few channels each side, never
/// the lineup: a press within them asks nothing, one that comes near their end reads on, and at an end of the lineup the other end
/// is read, so the keys go round.
/// </summary>
/// <remarks>Used on the UI thread; <see cref="Changed"/> is raised there.</remarks>
/// <param name="onFailed">Told why the lineup could not be read. The channel plays without it.</param>
public sealed class ChannelLineup(LiveTvApi api, Uri server, IUiDispatcher dispatcher, TimeProvider time, Action<Exception> onFailed) : IDisposable
{
    /// <summary>Channels read each side: a few presses without a request.</summary>
    internal const int EachSide = 5;

    /// <summary>A press this close to an end of what is held reads on, before it is needed.</summary>
    private const int NearEdge = 2;

    private static readonly TimeSpan[] Retry = [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30)];

    private readonly CancellationTokenSource _closing = new();
    private readonly WatchTimer _retry = new(time, dispatcher);
    private IReadOnlyList<TvChannel> _held = [];
    private int _offset;
    private int _total;
    private string? _channelId;
    private string? _anchor;
    private bool _answered;
    private int _failures;
    private int _endFailures;
    private int _reads;
    private TvChannel? _first;
    private TvChannel? _last;
    private bool _asksFirst;
    // The length of the lineup the last one was read for, or is being read for: its place is by it.
    private int _lastOf = -1;
    private int _generation;
    // Counts the lineups: an end of the one before is not this one's.
    private int _lineup;
    private bool _isClosed;

    public event EventHandler? Changed;

    /// <summary>No list has the channel: the profile hid it, or it is gone. Both keys then go to the first channel.</summary>
    public bool IsUnlisted { get; private set; }

    /// <summary>A read that may yet say where the keys go is on its way.</summary>
    public bool IsReading => _reads > 0;

    /// <summary>The profile has channels to list.</summary>
    public bool HasChannels => _total > 0 || First is not null;

    /// <summary>The lineup's first channel, once it is known.</summary>
    public TvChannel? First => _held.Count > 0 && _offset == 0 ? _held[0] : _first;

    private TvChannel? Last => _held.Count > 0 && ReachesEnd ? _held[^1] : _last;

    /// <summary>Where channel up goes: the next one, after the last the first. Null when that is nowhere else, or not known yet.</summary>
    public TvChannel? Up => _channelId is { } id ? UpFrom(id) : null;

    /// <summary>Where channel down goes: the one before, before the first the last.</summary>
    public TvChannel? Down => _channelId is { } id ? DownFrom(id) : null;

    /// <summary><see cref="Up"/>, counted from a channel nearby.</summary>
    public TvChannel? UpFrom(string channelId) => Other(channelId, IsUnlisted ? First : IndexOf(channelId) switch
    {
        < 0 => null,
        var at when at + 1 < _held.Count => _held[at + 1],
        _ => ReachesEnd ? First : null,
    });

    /// <summary><see cref="Down"/>, counted from a channel nearby.</summary>
    public TvChannel? DownFrom(string channelId) => Other(channelId, IsUnlisted ? First : IndexOf(channelId) switch
    {
        < 0 => null,
        0 => _offset == 0 ? Last : null,
        var at => _held[at - 1],
    });

    private bool ReachesEnd => _offset + _held.Count >= _total;

    /// <summary>The channel as the lineup has it, when it holds it.</summary>
    public TvChannel? Find(string channelId) => _held.FirstOrDefault(channel => channel.Id == channelId)
        ?? new[] { _first, _last }.FirstOrDefault(channel => channel?.Id == channelId);

    /// <summary>The keys count from <paramref name="channelId"/> now.</summary>
    public void From(string channelId)
    {
        if (channelId == _channelId)
        {
            return;
        }
        _channelId = channelId;
        IsUnlisted = false;
        _endFailures = 0;
        Follow();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The profile's channels changed: what is held stays until the new stretch is in.</summary>
    public void ReadAgain()
    {
        // The answer to a tune can name another lineup after the viewer has left.
        if (!_isClosed && _channelId is not null)
        {
            _lineup++;
            ForgetEnds();
            _failures = _endFailures = 0;
            ReadAround(_channelId);
        }
    }

    public void Dispose()
    {
        _isClosed = true;
        _generation++;
        _retry.Dispose();
        _closing.Cancel();
        _closing.Dispose();
    }

    private static TvChannel? Other(string channelId, TvChannel? channel) => channel?.Id == channelId ? null : channel;

    private int IndexOf(string channelId)
    {
        for (int i = 0; i < _held.Count; i++)
        {
            if (_held[i].Id == channelId)
            {
                return i;
            }
        }
        return -1;
    }

    // Reads what the next press may need.
    private void Follow()
    {
        if (_channelId is not { } id)
        {
            return;
        }
        int at = IndexOf(id);
        int left = _held.Count - 1 - at;
        bool nearOpenEdge = at >= 0 && ((at < NearEdge && _offset > 0) || (left < NearEdge && !ReachesEnd));
        if (_anchor != id && (at < 0 || (_answered && nearOpenEdge)))
        {
            ReadAround(id);
            return;
        }
        if (IsUnlisted || (at >= 0 && ReachesEnd && left < NearEdge && _offset > 0))
        {
            ReadFirst();
        }
        if (at >= 0 && _offset == 0 && at < NearEdge && !ReachesEnd)
        {
            ReadLast();
        }
    }

    private async void ReadAround(string id)
    {
        _anchor = id;
        _answered = false;
        _retry.Clear();
        int generation = ++_generation;
        _reads++;
        TvChannelPage? page = null;
        Exception? error = null;
        try
        {
            page = await api.ListChannelsAroundAsync(server, id, 2 * EachSide + 1, _closing.Token);
        }
        catch (Exception ex) when (ex is OperationCanceledException || LibraryErrors.IsExpected(ex) || ex is ProfileChangedException)
        {
            error = ex;
        }
        _reads--;
        if (generation != _generation)
        {
            return;
        }
        if (page is not null)
        {
            _held = page.Items;
            _offset = page.Position?.Offset ?? 0;
            _total = page.Position?.Total ?? page.Items.Count;
            _failures = 0;
            IsUnlisted = false;
        }
        else if (error is SiloApiException { Status: 404 })
        {
            // The lists do not hold the channel: an answer, not a failure.
            _held = [];
            _failures = 0;
            IsUnlisted = id == _channelId;
        }
        else
        {
            onFailed(error!);
            if (_failures < Retry.Length)
            {
                _retry.Set(Retry[_failures++], () => ReadAround(_channelId!));
            }
        }
        _answered = true;
        Follow();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void ForgetEnds()
    {
        _first = _last = null;
        _asksFirst = false;
        _lastOf = -1;
    }

    private async void ReadFirst()
    {
        if (First is not null || _asksFirst)
        {
            return;
        }
        _asksFirst = true;
        var (isCurrent, channel) = await ReadAtAsync(0);
        if (isCurrent)
        {
            _first = channel;
            _asksFirst = channel is not null;
            FollowLaterIf(channel is null);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    // Asked for by its place: a channel without a number comes after every numbered one, so no number reaches it.
    private async void ReadLast()
    {
        int total = _total;
        if (_lastOf == total)
        {
            return;
        }
        _lastOf = total;
        _last = null;
        var (isCurrent, channel) = await ReadAtAsync(total - 1);
        if (isCurrent && _lastOf == total)
        {
            _last = channel;
            _lastOf = channel is null ? -1 : total;
            FollowLaterIf(channel is null);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    // At an end of the lineup a key has nowhere to go until the other end is read. A read around the channel that waits to be
    // tried again follows by itself.
    private void FollowLaterIf(bool hasFailed)
    {
        if (hasFailed && !_retry.IsWaiting && _endFailures < Retry.Length)
        {
            _retry.Set(Retry[_endFailures++], Follow);
        }
    }

    private async Task<(bool IsCurrent, TvChannel? Channel)> ReadAtAsync(int offset)
    {
        int lineup = _lineup;
        _reads++;
        TvChannel? channel = null;
        try
        {
            channel = (await api.ListChannelsAtAsync(server, Math.Max(0, offset), 1, _closing.Token)).Items.LastOrDefault();
        }
        catch (Exception ex) when (ex is OperationCanceledException || LibraryErrors.IsExpected(ex) || ex is ProfileChangedException)
        {
            if (!_isClosed)
            {
                onFailed(ex);
            }
        }
        _reads--;
        return (lineup == _lineup && !_isClosed, channel);
    }
}
