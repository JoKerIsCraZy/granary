using Granary.Core.Api.LiveTv;

namespace Granary.Core.LiveTv.Watch;

/// <summary>The program a scheduled channel is in, and where in its file the channel is.</summary>
/// <param name="StartPositionSeconds">Where the channel was in the file as the answer was made.</param>
/// <param name="ReceivedAt">This PC's clock when the answer arrived.</param>
/// <param name="ClockOffset">The server's clock less this PC's at that moment.</param>
public sealed record OnAirTune(string FileId, string? MediaItemId, double StartPositionSeconds, DateTimeOffset SlotEndAt, TvProgram Program,
    DateTimeOffset ReceivedAt, TimeSpan ClockOffset)
{
    /// <summary>The next tune waits this long past a slot's end, so the server's clock has crossed it too.</summary>
    internal static readonly TimeSpan SlotEndSlack = TimeSpan.FromMilliseconds(400);

    /// <summary>When the slot is over by this PC's clock, with <see cref="SlotEndSlack"/>.</summary>
    public DateTimeOffset SlotOverAt => SlotEndAt - ClockOffset + SlotEndSlack;

    /// <summary>Seconds into the file where the channel is at <paramref name="now"/>, this PC's clock: nobody watches further.</summary>
    public double LivePosition(DateTimeOffset now) => StartPositionSeconds + Math.Max(0, (now - ReceivedAt).TotalSeconds);

    internal static OnAirTune? From(TvTune answer, DateTimeOffset receivedAt) =>
        answer is { IsOnAir: true, FileId: { Length: > 0 } file, Program: { } program, SlotEndAt: { } end }
            ? new OnAirTune(file, answer.MediaItemId, answer.StartPositionSeconds ?? 0, end, program, receivedAt, answer.ServerTime - receivedAt)
            : null;
}

/// <summary>What the channel the viewer is on gives to watch.</summary>
public abstract record ChannelTune(string ChannelId)
{
    /// <summary>The server has not said yet.</summary>
    public sealed record Tuning(string ChannelId) : ChannelTune(ChannelId);

    /// <summary>A scheduled channel in a program.</summary>
    /// <param name="PlayKey">Names one play of one program: another one means the player starts anew.</param>
    public sealed record OnAir(string ChannelId, OnAirTune Tune, string PlayKey) : ChannelTune(ChannelId);

    /// <summary>A live channel: it plays through a session. <paramref name="Program"/> is what its guide has on.</summary>
    public sealed record Live(string ChannelId, TvProgram? Program) : ChannelTune(ChannelId);

    /// <summary>Nothing to play until <paramref name="RetryAt"/>.</summary>
    /// <param name="IsBetween">The program's file was over before its slot.</param>
    public sealed record Unavailable(string ChannelId, bool IsBetween, DateTimeOffset RetryAt) : ChannelTune(ChannelId);

    /// <summary>The server did not answer; it is asked again at <paramref name="RetryAt"/>.</summary>
    public sealed record Failed(string ChannelId, Exception Error, DateTimeOffset RetryAt) : ChannelTune(ChannelId);

    /// <summary>The channel is not in the profile's lineup.</summary>
    public sealed record NotFound(string ChannelId) : ChannelTune(ChannelId);
}
