using Granary.Core.Api.Admin;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

internal static partial class InsightPresentation
{
    internal static InsightReport Titles(InsightTitles data, string? sort)
    {
        long Rank(long plays, long watch, long viewers) => sort switch { "watch_time" => watch, "viewers" => viewers, _ => plays };
        string Value(long rank) => sort == "watch_time" ? Time(rank) : Count(sort == "viewers" ? "viewerCount" : "playCount", rank);

        InsightSection List(string part, InsightTitle[]? titles, bool unfinished = false) =>
            new(Text($"titles.{part}.title"), [.. (titles ?? []).Select(t =>
            {
                long rank = Rank(t.Plays, t.WatchSeconds, t.Viewers);
                double remaining = t.Plays > 0 ? 1 - (double)t.CompletedPlays / t.Plays : 0;
                return new InsightRow(Name(t.Title, t.Year), [unfinished ? Percent(remaining) : Value(rank),
                    Join(t.Episodes > 0 ? Count("episodeCount", t.Episodes) : null, Time(t.WatchSeconds), Count("viewerCount", t.Viewers))],
                    unfinished ? remaining : rank, new(TitleId: t.ContentId));
            })], unfinished ? Text("titles.leastFinished.subtitle") : null, Empty: Text($"titles.{part}.empty"));

        return new([],
        [
            List("movies", data.Movies), List("shows", data.Shows),
            new(Text("titles.libraries.title"), [.. (data.Libraries ?? []).Select(l =>
            {
                long rank = Rank(l.Plays, l.WatchSeconds, l.Viewers);
                return new InsightRow(l.Name, [Value(rank)], rank, new(LibraryId: l.LibraryId));
            })], Empty: Text("titles.libraries.empty")),
            List("leastFinished", data.LeastFinished, true),
        ]);
    }

    internal static InsightReport Title(InsightTitleDetail data, TimeZoneInfo zone)
    {
        var s = data.Summary;
        var viewers = data.Viewers ?? [];
        var episodes = data.Episodes ?? [];
        var sections = new List<InsightSection>
        {
            Graph("detail.playsOverTime", null, [new("", [Text("activity.kpi.plays")],
                [.. (data.Buckets ?? []).Select(b => new InsightPoint(b.LabelDate, [b.Plays]))])]),
            new(Text("titleDetail.viewers.title"), [.. viewers.Select(v => new InsightRow(Join(v.Username, v.ProfileName),
                [Count("playCount", v.Plays), Time(v.WatchSeconds), Stamp(v.LastPlayedAt, zone)]))], Wide: true),
        };
        if (episodes.Length > 0)
        {
            sections.Add(new(Text("titleDetail.episodes.title"), [.. episodes.Select(e =>
                new InsightRow($"{e.SeasonNumber}×{e.EpisodeNumber}  {e.Title}", [Count("playCount", e.Plays), Time(e.WatchSeconds)], e.Plays))], Wide: true));
        }
        return new([new(Text("activity.kpi.plays"), Number(s.Plays)), new(Text("detail.viewers"), Number(s.Viewers)),
            new(Text("activity.kpi.watchTime"), Time(s.WatchSeconds)), new(Text("activity.kpi.completionRate"), Share(s.CompletedPlays, s.Plays))],
            [.. sections], Title: Name(data.Title, data.Year));
    }

    internal static InsightReport Library(InsightLibrary data, TimeZoneInfo zone)
    {
        var s = data.Summary;
        return new(
        [
            new(Text("library.kpi.played"), Percent(s.PlayedShare), Text("library.kpi.playedDetail", ("played", Number(s.PlayedTitles)),
                ("titles", Number(s.Titles)), ("titles_count", s.Titles)), "Success"),
            new(Text("library.kpi.neverStarted"), Number(s.NeverStarted), data.OldestHistoryAt is null ? null
                : Text("library.kpi.neverStartedSince", ("date", Stamp(data.OldestHistoryAt, zone)))),
            new(Text("library.kpi.added"), Number(s.AddedTitles), Text("library.kpi.addedDetail", ("played", Number(s.AddedPlayed))), "Primary"),
            new(Text("library.kpi.firstPlay"), s.MedianDaysToFirstPlay is { } days ? Text("library.kpi.firstPlayDays",
                ("days", NumberText.Decimal(days, 1, 0))) : AdminText.None, Text("library.kpi.firstPlayDetail")),
        ],
        [
            new(Text("library.coverage.title"), [.. (data.Libraries ?? []).Select(l => new InsightRow(l.Name,
                [Percent(l.PlayedShare), $"{Number(l.PlayedTitles)} / {Number(l.Titles)}"], l.PlayedShare, new(LibraryId: l.LibraryId)))],
                Text("library.coverage.subtitle"), Wide: true, Empty: Text("library.coverage.empty")),
            Bars("library.genres.title", data.Genres, "library.genres.subtitle", plays: true),
            Bars("library.ratings.title", data.ContentRatings, plays: true),
            Bars("library.decades.title", data.Decades, plays: true),
            Bars("library.firstPlay.title", data.TimeToFirstPlay, "library.firstPlay.subtitle",
                label: key => Text("library.firstPlay." + (key == "not_yet" ? "notYet" : key)), empty: "library.firstPlay.empty"),
            new(Text("library.unplayed.title"), [.. (data.RecentlyAddedUnplayed ?? []).Select(t =>
                new InsightRow(Name(t.Title, t.Year), [Join(t.LibraryName, Stamp(t.AddedAt, zone))], Link: new(TitleId: t.ContentId)))],
                Text("library.unplayed.subtitle"), Wide: true, Empty: Text("library.unplayed.empty")),
        ]);
    }

    internal static InsightReport People(InsightPeople data, TimeZoneInfo zone)
    {
        string Live(string name, bool live) => live ? Join(name, Text("people.liveBadge")) : name;
        InsightRow Account(InsightAccount a) => new(Live(a.Username, a.IsLive),
            [Time(a.WatchSeconds), Number(a.Plays), Percent(a.DirectRate), Percent(a.CompletionRate), Stamp(a.LastSeenAt, zone)],
            Link: new(UserId: a.UserId), Children: [.. (a.Profiles ?? []).Select(p => new InsightRow(Live(p.ProfileName, p.IsLive),
                [Time(p.WatchSeconds), Number(p.Plays), Share(p.DirectPlays, p.Plays), Percent(p.CompletionRate), Stamp(p.LastSeenAt, zone)],
                Link: new(UserId: a.UserId, ProfileId: p.ProfileId)))]);
        return new(
        [
            new(Text("people.kpi.activeAccounts"), Number(data.ActiveAccounts)),
            new(Text("people.kpi.activeProfiles"), Number(data.ActiveProfiles)),
            new(Text("people.kpi.totalWatchTime"), Time(data.TotalWatchSeconds)),
        ],
        [
            new("", [.. (data.Accounts ?? []).Select(Account)], Headers: [Text("people.column.account"), Text("people.column.watchTime"),
                Text("people.column.plays"), Text("people.column.directRate"), Text("people.column.completionRate"),
                Text("people.column.lastSeen")], Wide: true, Empty: Text("people.empty")),
        ], Partial(data.Coverage));
    }
}
