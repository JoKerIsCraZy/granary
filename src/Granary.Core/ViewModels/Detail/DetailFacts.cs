using System.Globalization;
using Granary.Core.Api.Catalog;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Cards;

namespace Granary.Core.ViewModels.Detail;

/// <summary>
/// The detail page's texts per item type: the title, the facts, the file's line, the Info dialog and
/// the labels of the primary actions, worded like Silo's web client (web/src/pages/ItemDetail/*Content.tsx) where it
/// has them.
/// </summary>
public static class DetailFacts
{
    public static bool IsVideo(string type) =>
        type is CatalogItemTypes.Movie or CatalogItemTypes.Series or CatalogItemTypes.Season or CatalogItemTypes.Episode;

    /// <summary>Season 0 holds the specials.</summary>
    public static bool IsSpecials(Season season)
    {
        ArgumentNullException.ThrowIfNull(season);
        return season.IsSpecials == true || season.SeasonNumber == 0;
    }

    /// <summary>The title the hero shows: a season shows its series, an episode "S03E01 · Chapter 1".</summary>
    public static string DisplayTitle(CatalogItemDetail item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Type switch
        {
            CatalogItemTypes.Season => string.IsNullOrWhiteSpace(item.SeriesTitle) ? item.Title : item.SeriesTitle,
            CatalogItemTypes.Episode when item.SeasonNumber is { } season && item.EpisodeNumber is { } episode =>
                DetailText.EpisodeTitle(season, episode, item.Title),
            _ => item.Title,
        };
    }

    /// <summary>What a series' list says about a season, as the season's own item: all of it but its cast and crew.</summary>
    public static CatalogItemDetail SeasonItem(Season season, CatalogItemDetail series, string seriesId)
    {
        ArgumentNullException.ThrowIfNull(season);
        ArgumentNullException.ThrowIfNull(series);
        return new CatalogItemDetail
        {
            ContentId = season.ContentId,
            Type = CatalogItemTypes.Season,
            Title = season.Title,
            SeriesId = seriesId,
            SeriesTitle = series.Title,
            SeasonNumber = season.SeasonNumber,
            EpisodeCount = season.EpisodeCount,
            AirDate = season.AirDate,
            Overview = season.Overview,
            PosterUrl = season.PosterUrl,
            PosterThumbhash = season.PosterThumbhash,
            PlayContentId = season.PlayContentId,
            UserData = season.UserData,
        };
    }

    /// <summary>The runtime in minutes: the played (or first) file's duration, else the metadata runtime (web: selectedMediaSummary).</summary>
    public static int? RuntimeMinutes(CatalogItemDetail item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return PlayedVersion(item) is { Duration: > 0 } version ? (int)Math.Round(version.Duration / 60.0, MidpointRounding.AwayFromZero) : item.Runtime;
    }

    /// <summary>
    /// The ratings as the server gives them, every one in its order: the server chose the sources (the web's ScoreRow
    /// shows them all).
    /// </summary>
    public static IReadOnlyList<DetailRating> Ratings(CatalogItemDetail item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return [.. item.Ratings
            .Where(r => r is not null && !string.IsNullOrWhiteSpace(r.Display) && !(string.IsNullOrWhiteSpace(r.Name) && string.IsNullOrWhiteSpace(r.Source)))
            .Select(r => new DetailRating(string.IsNullOrWhiteSpace(r.Name) ? r.Source.Trim().ToUpperInvariant() : r.Name.Trim(), r.Display.Trim(),
                string.IsNullOrWhiteSpace(r.Source) ? null : r.Source.Trim().ToLowerInvariant()))];
    }

    /// <summary>
    /// The primary button. A movie or episode resumes when it has a resume point. A series resumes an episode in
    /// progress, plays the next one when partly watched, and otherwise starts at the beginning, naming the episode
    /// once <paramref name="targetCode"/> is known: "Resume S02E05" (web: resolveLeafPrimaryAction,
    /// resolveSeriesPrimaryAction: "Start From Episode 1" without it, or "Browse Series" with nothing to play). A
    /// season's panel plays its first episode with a file, "Play First Episode" (web: SeasonDetails.tsx); an
    /// episode's button is "Play Episode".
    /// </summary>
    public static DetailPlayAction PlayAction(CatalogItemDetail item, WatchRollup? watch, string? firstEpisodeId = null, string? targetCode = null,
        string? resolvedContentId = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Type == CatalogItemTypes.Season)
        {
            return new DetailPlayAction(AppText.Get("web.detail.actions.playFirstEpisode"), Blank(firstEpisodeId));
        }
        if (item.Type is CatalogItemTypes.Ebook or CatalogItemTypes.Manga)
        {
            return new DetailPlayAction(AppText.Get("web.detail.books.read"), Blank(item.ContentId) ?? Blank(resolvedContentId));
        }
        if (item.Type == CatalogItemTypes.Series)
        {
            string? next = Blank(item.PlayContentId);
            if (next is null)
            {
                return new DetailPlayAction(AppText.Get("web.detail.actions.browseSeries"), null);
            }
            if (watch is { InProgressCount: > 0 } || watch?.IsInProgress == true)
            {
                return new DetailPlayAction(WithTarget("web.detail.actions.resume"), next, Resumes: true);
            }
            if (watch is { WatchedCount: > 0, Played: false })
            {
                return new DetailPlayAction(WithTarget("web.detail.actions.playNext"), next);
            }
            return new DetailPlayAction(Blank(targetCode) is null
                ? AppText.Get("web.detail.actions.startFromFirstEpisode", ("episode", 1))
                : WithTarget("web.detail.actions.play"), next);

            string WithTarget(string key) => Blank(targetCode) is { } code ? $"{AppText.Get(key)} {code}" : AppText.Get(key);
        }
        string target = Blank(item.PlayContentId) ?? item.ContentId;
        // Watched items store position 0, so any position is a live resume point, a rewatch included.
        if (watch?.IsInProgress == true || watch?.PositionSeconds > 0)
        {
            return new DetailPlayAction(AppText.Get("web.detail.actions.resume"), target, Resumes: true);
        }
        return new DetailPlayAction(item.Type == CatalogItemTypes.Episode
            ? AppText.Get("web.detail.actions.playEpisode")
            : AppText.Get("web.detail.actions.play"), target);
    }

    /// <summary>
    /// A movie or an episode stopped part way, one watched before included: it can be marked watched, which records a play, and
    /// unwatched, which drops the saved point (the web's <c>useDetailWatchedActions.ts</c>).
    /// </summary>
    public static bool IsPartlyWatched(string type, WatchRollup? watch) =>
        type is CatalogItemTypes.Movie or CatalogItemTypes.Episode && watch?.PositionSeconds > 0;

    /// <summary>The title counts as watched: played, and not begun again since.</summary>
    public static bool IsWatched(CatalogItemDetail item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return (item.UserData?.Played ?? item.UserState?.Played ?? false) && !IsPartlyWatched(item.Type, item.UserData);
    }

    /// <summary>The web's getWatchedActionLabel (pages/ItemDetail/watchedState.ts).</summary>
    public static string WatchedLabel(string type, bool isWatched) => type switch
    {
        CatalogItemTypes.Series => isWatched
            ? AppText.Get("web.detail.actions.markSeriesUnwatched") : AppText.Get("web.detail.actions.markSeriesWatched"),
        CatalogItemTypes.Season => isWatched
            ? AppText.Get("web.detail.actions.markSeasonUnwatched") : AppText.Get("web.detail.actions.markSeasonWatched"),
        _ => isWatched ? AppText.Get("web.detail.actions.markUnwatched") : AppText.Get("web.detail.actions.markWatched"),
    };

    private const int InfoCast = 25;

    /// <summary>"MOVIE" or "SERIES" over the hero's title, as the web's context line; empty for any other kind, which has none.</summary>
    public static string Kind(CatalogItemDetail item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Type switch
        {
            CatalogItemTypes.Movie => AppText.Upper(AppText.Get("web.detail.hero.typeMovie")),
            CatalogItemTypes.Series => AppText.Upper(AppText.Get("web.detail.hero.typeSeries")),
            _ => "",
        };
    }

    /// <summary>A movie's first studio or a series' first network, beside its kind; empty without one.</summary>
    public static string Studio(CatalogItemDetail item)
    {
        ArgumentNullException.ThrowIfNull(item);
        IReadOnlyList<string> names = item.Type switch
        {
            CatalogItemTypes.Movie => item.Studios,
            CatalogItemTypes.Series => item.Networks,
            _ => [],
        };
        return AppText.Upper(names.FirstOrDefault(name => !string.IsNullOrWhiteSpace(name))?.Trim() ?? "");
    }

    /// <summary>
    /// The facts under the title, each in a chip, in the order of the web's MetadataBadges: a movie's year, rating and
    /// runtime; a series' air years, rating, regular seasons and, once the seasons are read, all its episodes; a season's
    /// year and episodes; an episode's count of a row of several, runtime and air date. Unknown facts are left out. With
    /// <paramref name="showsAdvisoryAge"/>, a movie's or series' <see cref="AdvisoryAge"/> follows its rating.
    /// </summary>
    public static IReadOnlyList<DetailChip> Facts(CatalogItemDetail item, IReadOnlyList<Season>? seasons = null, int? listedEpisodes = null,
        bool showsAdvisoryAge = false, Episode? rangeRow = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        var advisory = showsAdvisoryAge ? Chip(AdvisoryAge(item), AdvisoryTip(item)) : null;
        DetailChip?[] facts = item.Type switch
        {
            CatalogItemTypes.Series =>
            [
                Chip(DetailText.AirYears(item.FirstAirDate, item.LastAirDate, item.Year)),
                Chip(item.ContentRating),
                advisory,
                Chip(SeasonsBadge(seasons?.Count(s => !IsSpecials(s)) is > 0 and var regular ? regular : item.SeasonCount)),
                Chip(EpisodesBadge(seasons?.Sum(s => s.EpisodeCount))),
            ],
            CatalogItemTypes.Season =>
            [
                Chip(DetailText.YearOf(item.AirDate) ?? DetailText.YearOf(item.ReleaseDate) ?? DetailText.Year(item.Year)),
                Chip(EpisodesBadge(item.EpisodeCount ?? listedEpisodes)),
            ],
            CatalogItemTypes.Episode =>
            [
                // "2 episodes" for the first episode of a row whose video holds several: the web's EpisodeRangeBadge.
                Chip(rangeRow is null ? null : DetailText.EpisodesPlayed(rangeRow)),
                Chip(DetailText.Runtime(RuntimeMinutes(item))),
                Chip(DetailText.Date(item.AirDate ?? item.ReleaseDate)),
            ],
            _ =>
            [
                Chip(DetailText.Year(item.Year) ?? DetailText.YearOf(item.ReleaseDate)),
                Chip(item.ContentRating),
                item.Type == CatalogItemTypes.Movie ? advisory : null,
                Chip(DetailText.Runtime(RuntimeMinutes(item))),
            ],
        };
        return [.. facts.OfType<DetailChip>()];

        static DetailChip? Chip(string? text, string? tip = null) =>
            string.IsNullOrWhiteSpace(text) ? null : new DetailChip(AppText.Upper(text.Trim()), Tip: tip);
    }

    /// <summary>
    /// A suggested minimum viewer age as the web's MetadataBadges words it: "Common Sense 13+", "MDBList 16+", or "13+" from
    /// a source it does not name; null without a positive age. It is not the certification, only shown beside it.
    /// </summary>
    public static string? AdvisoryAge(CatalogItemDetail item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.AdvisoryAge is not { } age || age <= 0)
        {
            return null;
        }
        return AdvisorySource(item) is { } source
            ? AppText.Get("web.detail.badges.advisorySource", ("source", source), ("age", age))
            : AppText.Get("web.detail.badges.advisory", ("age", age));
    }

    // "Common Sense suggests age 13 and up." for the mouse on the chip, as the web's title attribute.
    private static string? AdvisoryTip(CatalogItemDetail item) => item.AdvisoryAge is not { } age || age <= 0 ? null
        : AdvisorySource(item) is { } source ? AppText.Get("web.detail.badges.advisorySourceTitle", ("source", source), ("age", age))
        : AppText.Get("web.detail.badges.advisoryTitle", ("age", age));

    // The sources' own names, which no language translates.
    private static string? AdvisorySource(CatalogItemDetail item) => item.AdvisorySource?.Trim() switch
    {
        "commonsense" => "Common Sense",
        "mdblist" => "MDBList",
        _ => null,
    };

    /// <summary>
    /// The small line under the buttons: "Available version: 720P · H264 · EAC3 · 9.3 GB" for one file; null for a series
    /// or season, and for several files, which the Version picker lists instead. Never the file's name or path.
    /// </summary>
    public static string? AvailableVersionLine(CatalogItemDetail item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Versions.Count != 1)
        {
            return null;
        }
        var version = item.Versions[0];
        string line = string.Join(" · ", new[]
        {
            MediaCardFactory.ResolutionText(OverlayOf(version)),
            Upper(version.CodecVideo),
            Upper(version.CodecAudio),
            SizeText(version.FileSize),
        }.Where(p => !string.IsNullOrEmpty(p)));
        return line.Length > 0 ? AppText.Get("granary.detail.availableVersion", ("version", line)) : null;
    }

    /// <summary>The primary button's words: a movie or episode says where it resumes ("Resume at 1:02:33"), else the action's own.</summary>
    public static string PlayButtonText(CatalogItemDetail item, WatchRollup? watch, DetailPlayAction action)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(action);
        bool leaf = item.Type is not (CatalogItemTypes.Series or CatalogItemTypes.Season);
        return leaf && action.Resumes && watch?.PositionSeconds is >= 1 and var position
            ? AppText.Get("web.detail.actions.resumeAt", ("time", Clock(position)))
            : action.Label;
    }

    /// <summary>
    /// The Info dialog: the details (with the full overview, a series' regular seasons and episodes once its season list
    /// is read, a season's number and episodes), the cast, the crew by job, and each file's facts with the played file's
    /// audio as its badge words it ("EAC3 5.1"). File names and paths are left out: they are administrator data.
    /// Sections without rows are left out; so is the overview with <paramref name="withOverview"/> false, an unwatched
    /// episode's the profile hides.
    /// </summary>
    public static IReadOnlyList<DetailInfoSection> InfoSections(CatalogItemDetail item, IReadOnlyList<Season>? seasons = null, int? listedEpisodes = null,
        bool withOverview = true)
    {
        // As the hero's chips count them (Facts): the regular seasons, and every season's episodes.
        int? seasonCount = seasons?.Count(s => !IsSpecials(s)) is > 0 and var regular ? regular : item.SeasonCount;
        int? episodeCount = seasons?.Sum(s => s.EpisodeCount) is > 0 and var listed ? listed : item.EpisodeCount;
        var played = PlayedVersion(item);
        ArgumentNullException.ThrowIfNull(item);
        var sections = new List<DetailInfoSection>();
        // The labels are the web's for the same fields where it has them: its metadata editor's and its Media Info's.
        Add(AppText.Get("granary.detail.info.details"),
        [
            Row(AppText.Get("web.item.dialog.fieldTitle"), DisplayTitle(item)),
            Row(AppText.Get("web.item.editMetadata.originalTitle"),
                item.OriginalTitle is { } original && original.Trim() != item.Title.Trim() ? original : null),
            item.Type == CatalogItemTypes.Series
                ? Row(AppText.Get("granary.detail.info.aired"), DetailText.AirYears(item.FirstAirDate, item.LastAirDate, item.Year))
                : Row(AppText.Get("granary.detail.info.released"), item.Type == CatalogItemTypes.Movie
                    ? DetailText.Date(item.ReleaseDate) ?? DetailText.Year(item.Year)
                    : DetailText.Date(item.AirDate ?? item.ReleaseDate)),
            Row(AppText.Get("granary.detail.info.season"), item.Type == CatalogItemTypes.Season ? DetailText.SeasonLabel(item.SeasonNumber ?? 0) : null),
            Row(AppText.Get("web.detail.seasons.heading"), item.Type == CatalogItemTypes.Series ? SeasonsBadge(seasonCount) : null),
            Row(AppText.Get("web.detail.episodes.heading"), item.Type switch
            {
                CatalogItemTypes.Series => EpisodesBadge(episodeCount),
                CatalogItemTypes.Season => EpisodesBadge(item.EpisodeCount ?? listedEpisodes),
                _ => null,
            }),
            Row(AppText.Get("granary.detail.info.runtime"), DetailText.Runtime(RuntimeMinutes(item))),
            Row(AppText.Get("web.item.editMetadata.contentRating"), item.ContentRating),
            Row(AppText.Get("web.item.editMetadata.genres"), Joined(item.Genres)),
            Row(AppText.Get("web.item.editMetadata.countries"), Joined(item.Countries)),
            Row(AppText.Get("web.item.editMetadata.studios"), Joined(item.Studios)),
            Row(AppText.Get("web.item.editMetadata.networks"), Joined(item.Networks)),
            Row(AppText.Get("web.item.editMetadata.ratings"),
                Ratings(item) is { Count: > 0 } ratings ? string.Join(" · ", ratings.Select(r => r.AccessibleName)) : null),
            Row(AppText.Get("web.item.editMetadata.tagline"), item.Tagline),
            Row(AppText.Get("web.item.editMetadata.overview"), withOverview ? item.Overview : null, isSelectable: true),
        ]);
        Add(AppText.Get("web.detail.sections.cast"), [.. item.Cast
            .Where(c => c is not null && !string.IsNullOrWhiteSpace(c.Name))
            .OrderBy(c => c.Order)
            .Take(InfoCast)
            .Select(c => Row(c.Name, string.IsNullOrWhiteSpace(c.Character) ? "—" : c.Character))]);
        // The jobs as the server names them: values of the server, as the web's CrewList shows those it has no words for.
        Add(AppText.Get("web.detail.castCrew.crew"), [.. item.Crew
            .Where(c => c is not null && !string.IsNullOrWhiteSpace(c.Name) && !string.IsNullOrWhiteSpace(c.Job))
            .GroupBy(c => c.Job.Trim(), StringComparer.Ordinal)
            .Select(g => Row(g.Key, string.Join(", ", g.Select(c => c.Name.Trim()).Distinct(StringComparer.Ordinal))))]);
        for (int i = 0; i < item.Versions.Count; i++)
        {
            var version = item.Versions[i];
            // Several files as the web's Media Info numbers them: "Version 2".
            Add(item.Versions.Count == 1 ? AppText.Get("granary.detail.info.file") : AppText.Get("web.detail.versions.numbered", ("number", i + 1)),
            [
                Row(AppText.Get("web.detail.mediaInfo.row.edition"), version.EditionRaw),
                Row(AppText.Get("web.detail.mediaInfo.row.resolution"), MediaCardFactory.ResolutionText(OverlayOf(version))),
                Row(AppText.Get("web.detail.mediaInfo.video"), Upper(version.CodecVideo)),
                Row(AppText.Get("web.detail.mediaInfo.audio"), ReferenceEquals(version, played)
                    ? MediaCardFactory.AudioText(item.OverlaySummary) ?? Upper(version.CodecAudio)
                    : Upper(version.CodecAudio)),
                Row(AppText.Get("web.detail.mediaInfo.row.container"), Upper(version.Container)),
                Row(AppText.Get("web.detail.mediaInfo.row.fileSize"), SizeText(version.FileSize)),
                // The file's overall bitrate in whole kbps, as the web's media info (mediaSpecSections.ts, formatBitrate).
                Row(AppText.Get("web.detail.mediaInfo.row.bitrate"), version.Bitrate > 0 ? MediaText.Bitrate(version.Bitrate) : null),
                Row(AppText.Get("web.detail.mediaInfo.row.duration"),
                    version.Duration > 0 ? DetailText.Runtime((int)Math.Round(version.Duration / 60d, MidpointRounding.AwayFromZero)) : null),
            ]);
        }
        return sections;

        void Add(string title, DetailInfoRow?[] rows)
        {
            List<DetailInfoRow> kept = [.. rows.OfType<DetailInfoRow>()];
            if (kept.Count > 0)
            {
                sections.Add(new DetailInfoSection(title, kept));
            }
        }

        static DetailInfoRow? Row(string label, string? value, bool isSelectable = false) =>
            string.IsNullOrWhiteSpace(value) ? null : new DetailInfoRow(label.Trim(), value.Trim(), isSelectable);

        static string? Joined(IReadOnlyList<string> values) =>
            values.Any(v => !string.IsNullOrWhiteSpace(v)) ? string.Join(", ", values.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim())) : null;
    }

    // "3 Seasons", "10 Episodes", as the web's MetadataBadges count them; null without a count.
    internal static string? SeasonsBadge(int? count) => count is > 0 and var n
        ? AppText.Get("web.detail.badges.seasons", ("count", n), ("count_text", AppText.Number(n)))
        : null;

    internal static string? EpisodesBadge(int? count) => count is > 0 and var n
        ? AppText.Get("web.detail.badges.episodes", ("count", n), ("count_text", AppText.Number(n)))
        : null;

    private static string? Upper(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim().ToUpperInvariant();

    // "9.3 GB", "700.0 MB", as the web's media info writes a file's size (formatFileSize).
    private static string? SizeText(long bytes) => bytes > 0 ? MediaText.FileSize(bytes) : null;

    // "1:02:33", "12:05", in the screen's digits as the web's formatTime.
    internal static string Clock(double seconds)
    {
        var time = TimeSpan.FromSeconds(Math.Floor(seconds));
        return NumberText.Digits(time.TotalHours >= 1
            ? string.Create(CultureInfo.InvariantCulture, $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}")
            : string.Create(CultureInfo.InvariantCulture, $"{time.Minutes}:{time.Seconds:00}"));
    }

    // The file the viewer played last, else the first one.
    private static FileVersion? PlayedVersion(CatalogItemDetail item) =>
        item.Versions.FirstOrDefault(v => v.FileId.Length > 0 && v.FileId == item.UserData?.LastFileId) ?? item.Versions.FirstOrDefault();

    private static CatalogItemOverlay OverlayOf(FileVersion version) =>
        new() { Resolution = version.Resolution, Hdr = version.Hdr ? "HDR" : null };

    private static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;
}
