using Granary.Core.Api.Images;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>How a channel is drawn beside its programs: its number and name, and the tile with its logo or its letters.</summary>
/// <param name="Label">Its number and name as one phrase.</param>
/// <param name="Color">The color an administrator gave it; null without one.</param>
/// <param name="LogoTone">The art of a logo without a ground of its own: <c>light</c> or <c>dark</c>.</param>
public sealed record TvChannelLook(string Id, string Number, string Name, string Label, string Monogram, TvChannelColor? Color, Uri? Logo,
    string? LogoTone, bool IsUnplayable)
{
    public bool HasNumber => Number.Length > 0;

    public static TvChannelLook Of(TvChannel channel, Uri server)
    {
        ArgumentNullException.ThrowIfNull(channel);
        return new(channel.Id, channel.Number ?? "", channel.Name, TvText.ChannelName(channel), TvMonogram.Of(channel.Name),
            TvChannelColors.Known(channel.Color), TvPictures.Logo(server, channel.LogoUrl), channel.LogoTone, channel.Unplayable is not null);
    }
}

/// <summary>
/// The picture of a program on a channel: the library's backdrop, else the guide's own picture, else the library's poster whole,
/// else the channel's color with its logo (the web's <c>ProgramArtwork.tsx</c>).
/// </summary>
public sealed record TvArtworkLook(TvChannelLook Channel, Uri? Backdrop = null, string? BackdropThumbhash = null, Uri? Poster = null,
    string? PosterThumbhash = null, Uri? Picture = null)
{
    // The widest a card is drawn, at 200 %: the picture comes at the next size the server keeps.
    private const int PictureWidth = 640;

    public static TvArtworkLook Of(TvChannelLook channel, TvSlot? slot, Uri server)
    {
        var summary = slot?.Summary;
        return new(channel, ArtworkUrl.Resolve(server, summary?.BackdropUrl), summary?.BackdropThumbhash, ArtworkUrl.Resolve(server, summary?.PosterUrl),
            summary?.PosterThumbhash, TvPictures.Program(server, slot?.Program.ImageUrl, PictureWidth));
    }
}

/// <summary>The one thing a program's title is marked with.</summary>
public enum TvProgramMark
{
    None,

    /// <summary>A broadcast as it happens, while it is on.</summary>
    Live,
    Premiere,

    /// <summary>A first airing.</summary>
    New,
}
