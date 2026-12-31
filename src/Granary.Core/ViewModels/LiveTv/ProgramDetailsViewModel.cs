using Granary.Core.Abstractions;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>
/// The details of what a channel shows (the web's <c>ProgramSheet.tsx</c>). They open with what the card knows; the channel's
/// own read then lists what follows, and they go on with the channel when the program ends.
/// </summary>
public sealed class ProgramDetailsViewModel : ProgramPanelViewModel
{
    private readonly ChannelPlaying _channel;
    private TvOnNowItem _item;
    private TvSlot _slot;

    /// <param name="isFavorite">As the card shows it: a star just turned may still be on its way to the server.</param>
    internal ProgramDetailsViewModel(TvOnNowItem item, bool isFavorite, IOnNowHost host, LiveTvApi api, TimeProvider time, INavigationService navigation, ILogger logger)
        : base(TvPanel.Of(item.Channel, SlotOf(item), []), isFavorite, host, api, navigation, logger)
    {
        _item = item;
        _slot = SlotOf(item);
        _channel = new ChannelPlaying(item.Channel.Id, item, host, time, logger);
        _channel.Read += (_, _) => OnRead();
        _channel.Ticked += (_, _) => Tick();
        Show();
    }

    /// <summary>The loop that follows the channel, for tests.</summary>
    internal Task Following => _channel.Following;

    internal void Start() => _channel.Start();

    internal void Stop() => _channel.Stop();

    /// <summary>The schedule may have changed: the channel is read again.</summary>
    internal void Refresh() => _channel.Refresh();

    /// <summary>Counts on, and goes on to the program that began meanwhile.</summary>
    internal void Tick()
    {
        // Between a program's end and the next answer the last one stays, without being said to be on.
        if (_channel.Playing.Now is { Program.IsUnlisted: false } now)
        {
            _slot = now;
        }
        Show();
    }

    private void OnRead()
    {
        _item = _channel.Item!;
        // One that names nothing on air is of the moment the program ended: the program shown stays.
        if (_item.Now is { Program.IsUnlisted: false } now)
        {
            _slot = now;
        }
        if (!Host.IsSavingFavorite(_item.Channel.Id))
        {
            IsFavorite = _item.Channel.Favorite;
        }
        Show();
    }

    private void Show() => Draw(TvPanel.Of(_item.Channel, _slot, _channel.Playing.Upcoming));

    private static TvSlot SlotOf(TvOnNowItem item) => item.Now ?? throw new ArgumentException("A channel that shows nothing has no details.", nameof(item));
}
