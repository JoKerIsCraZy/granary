using Granary.Core.Api.Catalog;
using Granary.Core.Api.Images;
using Granary.Core.Settings;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Detail;

namespace Granary.Core.Playback;

/// <summary>
/// One playing pick, as Apple's PlayerShuffleState. An advance whose answer was lost can leave the server on
/// a title the player has not played yet. That current title is then the offer, and a retry still names the one
/// on screen. Only the server's next can be exchanged with Pick Another.
/// </summary>
internal sealed class ShufflePlayback(LibraryShuffle shuffle, string playing, Uri server)
{
    internal string Id => Latest.Id;

    internal string Playing => playing;

    internal Uri Server => server;

    internal LibraryShuffle Latest { get; private set; } = shuffle;

    internal bool IsExhausted { get; set; }

    internal bool CanPickAnother => !IsExhausted && Latest.Current?.ContentId == playing
        && Latest.Next is { CanPlay: true } next && next.ContentId != playing;

    internal void Update(LibraryShuffle answer)
    {
        Latest = answer;
        IsExhausted = false;
    }

    internal string Label
    {
        get
        {
            if (Latest.Scope is not { } scope)
            {
                return "";
            }
            string title = scope.Title ?? "";
            if (scope.Kind == CatalogItemTypes.Season)
            {
                title = (Latest.Current?.SeasonNumber ?? Latest.Next?.SeasonNumber) is { } number
                    ? DetailText.SeasonLabel(number) : AppText.Get("web.detail.seasons.seasonFallback");
            }
            if (!string.IsNullOrWhiteSpace(scope.ParentTitle))
            {
                title = AppText.Get("web.player.shuffle.scopeWithParent", ("parent", scope.ParentTitle), ("title", title));
            }
            return title.Length > 0 ? AppText.Get("upNext.shuffling", ("scope", title)) : "";
        }
    }

    // The web's shuffleNextEpisodeRef: a movie's backdrop, an episode's own still with its spoiler switches.
    internal NextEpisode? Offer()
    {
        var pick = Latest.Current?.ContentId == playing ? Latest.Next : Latest.Current;
        if (IsExhausted || pick is not { CanPlay: true } || pick.ContentId == playing)
        {
            return null;
        }
        bool episode = pick.Type == CatalogItemTypes.Episode;
        bool poster = episode && !string.IsNullOrWhiteSpace(pick.PosterUrl);
        return new NextEpisode(pick.ContentId, pick.SeasonNumber ?? 0, pick.EpisodeNumber ?? 0, pick.Title)
        {
            IsMovie = !episode,
            SeriesTitle = episode ? pick.SeriesTitle : null,
            LabelsByDate = episode && pick.EpisodeLabels == "air_date",
            AirDate = pick.AirDate ?? pick.ReleaseDate,
            RuntimeMinutes = pick.Runtime ?? 0,
            Overview = pick.Overview,
            StillUrl = ArtworkUrl.Resolve(server, poster ? pick.PosterUrl : pick.BackdropUrl),
            StillIsEpisodeStill = poster ? pick.PosterIsEpisodeStill : pick.BackdropIsEpisodeStill,
            IsUnwatched = episode && EpisodeSpoilers.IsUnwatched(pick.UserState?.Played == true, null, pick.PositionSeconds),
        };
    }
}
