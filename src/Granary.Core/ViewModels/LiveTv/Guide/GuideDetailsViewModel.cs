using Granary.Core.Abstractions;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv.Guide;
using Granary.Core.LiveTv.Watch;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.LiveTv.Guide;

/// <summary>
/// The details of a cell of the guide: the one that is picked, or the one the mouse asks about. A run of short programs has no title
/// in the guide, so while it is on air its channel is asked what plays in it.
/// </summary>
public sealed class GuideDetailsViewModel : ProgramPanelViewModel, IDisposable
{
    /// <summary>A program is asked for by itself once the viewer rests on it: walking the guide passes many.</summary>
    internal static readonly TimeSpan Rest = TimeSpan.FromMilliseconds(200);

    private readonly TimeProvider _time;
    private readonly WatchTimer _resting;
    private GuideRow _row;
    private GuideCell _cell;
    private string? _restsOn;
    private (string ChannelId, ChannelPlaying Channel)? _playing;
    private bool _isStopped;

    internal GuideDetailsViewModel(GuideRow row, GuideCell cell, IOnNowHost host, LiveTvApi api, INavigationService navigation, IUiDispatcher dispatcher, TimeProvider time,
        ILogger logger) : base(TvPanel.Of(row, cell, host.Now), row.Channel.Favorite, host, api, navigation, logger)
    {
        _time = time;
        _resting = new WatchTimer(time, dispatcher);
        (_row, _cell) = (row, cell);
        Tick();
    }

    /// <summary>The channel's own read, for tests.</summary>
    internal Task Following => _playing?.Channel.Following ?? Task.CompletedTask;

    /// <summary>Shows another cell, or the same as it was read again.</summary>
    internal void Show(GuideRow row, GuideCell cell)
    {
        bool isSame = row == _row && cell == _cell && !_isStopped;
        (_row, _cell, _isStopped) = (row, cell, false);
        if (!Host.IsSavingFavorite(row.Channel.Id))
        {
            IsFavorite = row.Channel.Favorite;
        }
        if (!isSame)
        {
            Tick();
        }
    }

    /// <summary>Nobody looks at them any more.</summary>
    internal void Stop()
    {
        _isStopped = true;
        _resting.Clear();
        _restsOn = null;
        StopPlaying();
    }

    /// <summary>Counts on.</summary>
    internal void Tick()
    {
        if (!_isStopped)
        {
            AskWhatPlays();
            Draw(TvPanel.Of(_row, _cell, Host.Now) with { Playing = TvPanel.PlayingIn(_cell, _playing?.Channel.Playing.Now, Host.Now) });
        }
    }

    /// <summary>The schedule may have changed: what plays inside a run is asked for again.</summary>
    internal void Refresh() => _playing?.Channel.Refresh();

    public void Dispose() => Stop();

    private protected override void AskFor(string programId)
    {
        if (_restsOn != programId || !_resting.IsWaiting)
        {
            _restsOn = programId;
            _resting.Set(Rest, () => _ = ReadOwnAsync(programId));
        }
    }

    private void AskWhatPlays()
    {
        bool isRunOnAir = _cell.Kind == GuideCellKind.Block && _cell.Times.Holds(Host.Now);
        if (!isRunOnAir)
        {
            StopPlaying();
        }
        else if (_playing?.ChannelId != _row.Channel.Id)
        {
            StopPlaying();
            var channel = new ChannelPlaying(_row.Channel.Id, null, Host, _time, Logger);
            channel.Read += (_, _) => Tick();
            channel.Ticked += (_, _) => Tick();
            _playing = (_row.Channel.Id, channel);
            channel.Start();
        }
    }

    private void StopPlaying()
    {
        _playing?.Channel.Stop();
        _playing = null;
    }
}
