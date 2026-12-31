using Granary.Core.Api.LiveTv;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>
/// The stars saved while a page is open, counted, each channel's last one with its count: a read asked for before a save may answer
/// after it, with the star as it was.
/// </summary>
internal sealed class SavedStars
{
    private readonly Dictionary<string, (bool IsFavorite, int Count)> _stars = new(StringComparer.Ordinal);

    /// <summary>How many were saved, to be noted as a read is asked for.</summary>
    public int Count { get; private set; }

    public void Note(string channelId, bool isFavorite) => _stars[channelId] = (isFavorite, ++Count);

    /// <summary>A channel as an answer has it that was asked for when so many stars were saved.</summary>
    public TvChannel On(TvChannel channel, int saved) =>
        _stars.TryGetValue(channel.Id, out var star) && star.Count > saved ? channel with { Favorite = star.IsFavorite } : channel;
}
