using Granary.Core.LiveTv.Watch;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>What the player shows in place of a channel's picture.</summary>
/// <param name="Status">What is happening, under the channel and what is on it; empty when nothing is.</param>
/// <param name="Title">Why there is no picture; empty while one is on its way.</param>
/// <param name="CanRetry">The viewer may try again by hand.</param>
/// <param name="IsCard">A card with only the words (the web's <c>ChannelMessage</c>), instead of the channel's own cover (<c>LiveTuneCover</c>).</param>
/// <param name="IsBusy">It is tried again by itself: the card has a ring.</param>
/// <param name="Next">What the channel waits for, on a card.</param>
public sealed record ChannelCover(string Status = "", string Title = "", string Detail = "", bool CanRetry = false, bool IsCard = false,
    bool IsBusy = false, TvUpNext? Next = null)
{
    public bool HasStatus => Status.Length > 0;

    public bool HasTitle => Title.Length > 0;

    public bool HasDetail => Detail.Length > 0;

    public bool HasNext => Next is not null;

    /// <summary>All of it in one sentence after the other, for a screen reader.</summary>
    public string Spoken => string.Join(". ", new[] { Title, Detail, Status, Next is { } next ? $"{next.Time} {next.Heading}" : "" }.Where(part => part.Length > 0));

    internal static ChannelCover Of(LiveMessage message, DateTimeOffset now) => new(
        Status: message.RetryAt is { } retry ? LiveText.Wait(retry - now) : "", Title: message.Title, Detail: message.Detail, CanRetry: message.CanRetry);
}
