using Granary.Core.Api.Admin;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

public sealed record InsightProfileChoice(string Id, string Label);
public sealed record InsightDetailScope(string Description, InsightHistoryFilter History, InsightProfileChoice[] Profiles,
    string? ItemId = null, string? Person = null);

// PersonDetailSheet.tsx and TitleDetailSheet.tsx use different metrics, even for the same viewing window.
internal static partial class InsightPresentation
{
    private static string Window(DateTimeOffset? from, DateTimeOffset? to, TimeZoneInfo zone)
    {
        if (from is not { } first || to is not { } end || first >= end)
        {
            return "";
        }
        // The API's upper bound is exclusive.
        string Date(DateTimeOffset at) => DateText.MediumDate(TimeZoneInfo.ConvertTime(at, zone).DateTime);
        return Text("detail.window", ("from", Date(first)), ("to", Date(end.AddTicks(-1))));
    }

    private static string PlayMethods(InsightPlayTotals s) => Text("devices.kpi.directPlayDetail",
        ("direct", Number(s.DirectPlays)), ("remux", Number(s.RemuxPlays)), ("transcode", Number(s.TranscodePlays)));

    private static InsightCard WatchCard(InsightPlayTotals s) =>
        new(Text("activity.kpi.watchTime"), Time(s.WatchSeconds), Count("sessionCount", s.Sessions));

    private static InsightCard CompletionCard(InsightPlayTotals s, double rate) =>
        new(Text("activity.kpi.completionRate"), Percent(rate),
            Text("activity.kpi.completionDetail", ("completed", Number(s.CompletedPlays)), ("total", Number(s.Plays))), "Success");

    internal static InsightReport Person(InsightPlayback activity, InsightTitles? titles, InsightDevices? devices,
        InsightFilters filters, InsightLink link, TimeZoneInfo zone, string? username, InsightUserProfiles? profiles)
    {
        var choices = (profiles is { Page.HasMore: false } ? profiles.Items ?? [] : [])
            .Where(p => !string.IsNullOrWhiteSpace(p.Id)).DistinctBy(p => p.Id)
            .Select(p => new InsightProfileChoice(p.Id, ProfileName(p.Name, p.Id))).ToList();
        string? heading = username;
        if (link.ProfileId is { Length: > 0 } id)
        {
            var selected = choices.Find(p => p.Id == id);
            if (selected is null)
            {
                selected = new(id, ProfileName(null, id));
                choices.Add(selected);
            }
            heading = selected.Label;
        }
        var s = activity.Summary;
        var scope = new InsightHistoryFilter(activity.From, activity.To, filters.LibraryId, link.UserId, link.ProfileId);
        return new(
        [
            new(Text("activity.kpi.plays"), Number(s.Plays), Text("activity.kpi.playsBreakdown",
                ("movie_count", s.Movies), ("movies", Number(s.Movies)), ("episode_count", s.Episodes), ("episodes", Number(s.Episodes)))),
            WatchCard(s),
            CompletionCard(s, s.CompletionRate),
            new(Text("devices.kpi.directPlayRate"), Percent(s.Plays > 0 ? (double)s.DirectPlays / s.Plays : 0), PlayMethods(s)),
        ],
        [
            DetailPlays(activity.Buckets, activity.From, activity.To, activity.Tz, activity.BucketUnit, Text("activity.volume.empty")),
            new(Text("personDetail.topTitles"), [.. (titles?.Movies ?? []).Concat(titles?.Shows ?? [])
                .OrderByDescending(t => t.Plays).ThenByDescending(t => t.WatchSeconds).Take(8)
                .Select(t => new InsightRow(CatalogName(t.Title, t.Year), [Count("playCount", t.Plays), Time(t.WatchSeconds)],
                    t.Plays, link with { TitleId = t.ContentId, Person = heading }))], Wide: true,
                Empty: titles is null ? Text("loadError") : Text("detail.noPlays")),
            new(Text("personDetail.clients"), [.. (devices?.Matrix ?? []).Take(6).Select(c => new InsightRow(
                Join(string.IsNullOrWhiteSpace(c.ClientName) ? Text("devices.unknownClient") : c.ClientName, c.DevicePlatform),
                [Count("sessionCount", c.TotalSessions), Text("personDetail.clientDirectRate", ("percent", Rate(c.DirectRate)))],
                c.TotalSessions))], Wide: true, Empty: devices is null ? Text("loadError") : Text("personDetail.clientsEmpty")) { Series = 1 },
        ], Title: heading)
        {
            Scope = new(Window(activity.From, activity.To, zone), scope, [.. choices]),
        };
    }

    internal static InsightReport Title(InsightTitleDetail data, TimeZoneInfo zone, InsightFilters filters, InsightLink link, string? person)
    {
        var s = data.Summary;
        bool series = data.Kind == "series" || (data.Kind is null && data.Episodes is { Length: > 0 });
        string? id = string.IsNullOrWhiteSpace(data.ContentId) ? link.TitleId : data.ContentId;
        string? kind = data.Kind is "series" or "movie" ? Text($"titleDetail.kind.{data.Kind}") : null;
        var scope = new InsightHistoryFilter(data.From, data.To, filters.LibraryId, filters.UserId, link.ProfileId,
            MediaItemId: series ? null : id, SeriesId: series ? id : null);
        var sections = new List<InsightSection>
        {
            DetailPlays(data.Buckets, data.From, data.To, data.Tz, data.BucketUnit, Text("activity.volume.empty")),
            new(Text("titleDetail.viewers.title"), [.. (data.Viewers ?? []).Select(v =>
            {
                string when = v.LastPlayedAt is { } at ? DateText.MediumDate(TimeZoneInfo.ConvertTime(at, zone).DateTime) : "";
                return new InsightRow(ProfileName(v.ProfileName, v.ProfileId),
                    [Count("playCount", v.Plays), Join(Time(v.WatchSeconds), when)],
                    Link: string.IsNullOrWhiteSpace(v.UserId) ? null : new(UserId: v.UserId, ProfileId: v.ProfileId))
                    { Detail = Join(v.Username, Progress(v, data.DurationSeconds)) };
            })], Wide: true, Empty: Text("detail.noPlays"))
            {
                Footer = data.ViewersTruncated ? Text("titleDetail.viewers.truncated") : null,
            },
        };
        if (series)
        {
            sections.Add(new(Text("titleDetail.episodes.title"), [.. (data.Episodes ?? []).Select(e =>
                new InsightRow(Join(Code(e), e.Title), [Count("playCount", e.Plays), Count("viewerCount", e.Viewers)]))],
                Wide: true, Empty: Text("detail.noPlays"))
            {
                Footer = data.EpisodesTruncated ? Text("titleDetail.episodes.truncated") : null,
            });
        }
        return new(
        [
            new(Text("activity.kpi.plays"), Number(s.Plays), PlayMethods(s)),
            new(Text("detail.viewers"), Number(s.Viewers)),
            WatchCard(s),
            CompletionCard(s, s.Plays > 0 ? (double)s.CompletedPlays / s.Plays : 0),
        ], [.. sections], Title: CatalogName(data.Title, data.Year))
        {
            Scope = new(Join(kind, Window(data.From, data.To, zone)), scope, [], id, person),
        };

        static string? Code(InsightEpisode episode) =>
            episode.SeasonNumber is { } season && episode.EpisodeNumber is { } number
                ? AppText.Get("web.admin.dashboard.widgets.nowPlaying.episodeFallback", ("season", Number(season)), ("episode", Number(number)))
                : null;

        static string? Progress(InsightViewer viewer, double? duration)
        {
            if (viewer.LastEpisode is { } last)
            {
                return Text("titleDetail.viewers.lastEpisode", ("episode", Join(Code(last), last.Title)));
            }
            if (viewer.FurthestPositionSeconds is not > 0)
            {
                return null;
            }
            var position = AdminText.Duration((long)viewer.FurthestPositionSeconds.Value);
            return duration is > 0 ? Text("titleDetail.viewers.furthest", ("position", position),
                ("duration", AdminText.Duration((long)duration.Value))) :
                Text("titleDetail.viewers.furthestNoDuration", ("position", position));
        }
    }
}
