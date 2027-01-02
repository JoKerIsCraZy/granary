using Granary.Core.Api.Companion;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Player.Companion;

/// <summary>What a recap without bullets says, and which episodes one with bullets covers (the web's <c>recapStatus.ts</c> and <c>recapSpan.ts</c>).</summary>
internal static class RecapTexts
{
    /// <summary>It is being written, or about to be.</summary>
    public static bool IsWaiting(RecapSection section, bool isRefused) =>
        section.State == CompanionStates.Preparing || (section.IsNotStarted && !isRefused);

    /// <summary>Null for a recap that is ready or on its way. A failed one offers no retry: the server tries again by itself.</summary>
    public static CompanionNotice? Notice(RecapSection section, bool isLastSeason, bool isRefused)
    {
        if (section.IsReady || IsWaiting(section, isRefused))
        {
            return null;
        }
        return CompanionNotice.Of(section.State switch
        {
            CompanionStates.Off => "web.player.companion.state.off",
            CompanionStates.Empty when section.Reason == RecapReasons.NotAPremiere => "web.player.companion.state.notAPremiere",
            CompanionStates.Empty when isLastSeason => "web.player.companion.state.noEarlierSeason",
            CompanionStates.Empty => "web.player.companion.state.nothingEarlier",
            _ => "web.player.companion.state.failed",
        });
    }

    /// <summary>"Season 2 · Episodes 3–8": the episodes the bullets name, since the server sends no range for "Previously on".</summary>
    public static string Scope(RecapSection? section)
    {
        var episodes = (section?.Bullets ?? []).Select(b => b.Episode).OfType<RecapEpisode>().ToList();
        if (section is not { IsReady: true } || episodes.Count == 0)
        {
            return "";
        }
        int season = episodes[0].Season;
        int first = episodes.Min(e => e.Number);
        int last = episodes.Max(e => e.Number);
        return first == last
            ? AppText.Get("web.player.companion.previously.scopeEpisode", ("season", season), ("episode", first))
            : AppText.Get("web.player.companion.previously.scopeRange", ("season", season), ("first", first), ("last", last));
    }
}
