using Granary.Core.Api.Admin;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

internal static partial class InsightPresentation
{
    /// <summary>The Downloads tab's table, as the web's <c>DownloadsTab.tsx</c>.</summary>
    /// <param name="isFiltered">A view or an account narrows the list, so an empty one says so.</param>
    internal static InsightReport Downloads(InsightDownloads data, TimeZoneInfo zone, bool isFiltered) => new([],
    [
        new(Text("downloads.title"), [.. (data.Items ?? []).Select(sent => DownloadRow(sent, zone))], Text("downloads.subtitle"),
            [Text("downloads.column.started"), Text("downloads.column.file"), Text("downloads.column.account"), Text("downloads.column.app"),
                Text("downloads.column.sent"), Text("downloads.column.speed")],
            Wide: true, Empty: Text(isFiltered ? "downloads.emptyFiltered" : "downloads.empty")) { Downloads = true },
    ]);

    private static InsightRow DownloadRow(InsightDownload sent, TimeZoneInfo zone)
    {
        bool isEpisode = !string.IsNullOrWhiteSpace(sent.SeriesTitle);
        string title = First(sent.SeriesTitle, sent.MediaTitle)
            ?? AppText.Get("web.common.activity.title.file", ("id", sent.MediaFileId ?? AdminText.None));
        // Without an app's name its user agent stands in for it, so it is not told twice.
        bool isNamed = !string.IsNullOrWhiteSpace(sent.ClientName);
        string bytes = AdminText.DataTotal(sent.BytesSent);
        return new(title, [])
        {
            Stacked =
            [
                Cell(Stamp(sent.StartedAt, zone), sent.Active ? null : HistoryDuration(sent.LastByteAt - sent.StartedAt))
                    with { Badge = sent.Active ? Text("downloads.active") : null },
                Named(title, isEpisode ? sent.MediaTitle : null, DownloadKind(sent.Kind)),
                Named(First(sent.Username) ?? AdminText.None, sent.ClientIp),
                Named(First(sent.ClientName, sent.UserAgent) ?? Text("downloads.unknownApp"),
                    isNamed ? sent.ClientVersion : null, isNamed ? sent.UserAgent : null),
                Cell(sent.FileSize is > 0 and { } size ? Text("downloads.sentOfSize", ("sent", bytes), ("size", AdminText.DataTotal(size))) : bytes,
                    Count("downloads.requests", sent.RequestCount)),
                Cell(Pace(sent.PlaybackPace)) with { Badge = sent.AtPlaybackSpeed ? Text("downloads.atPlaybackSpeed") : null },
            ],
        };
    }

    private static InsightCell Cell(string main, params string?[] details) =>
        new(main, [.. details.OfType<string>().Where(detail => !string.IsNullOrWhiteSpace(detail))]);

    private static InsightCell Named(string main, params string?[] details) => Cell(main, details) with { IsName = true };

    private static string? First(params string?[] values) => values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

    // How long the file was on its way; "0m" when no byte arrived, as the web's formatHistoryDuration.
    private static string HistoryDuration(TimeSpan? span) => span is { TotalSeconds: > 0 } time
        ? AdminInsightRow.Duration(time.TotalSeconds) : AppText.Get("web.admin.history.duration.none");

    // "0.9× playback speed": one place under 10.
    private static string Pace(double? pace) => pace is { } rate
        ? Text("downloads.pace", ("pace", NumberText.Grouped(rate, 0, rate < 10 ? 1 : 0))) : AdminText.None;

    private static string DownloadKind(string? kind) => kind switch
    {
        "direct_download" => Text("downloads.kind.direct_download"),
        "managed_download" => Text("downloads.kind.managed_download"),
        "jellyfin_download" => Text("downloads.kind.jellyfin_download"),
        "proxy_download" => Text("downloads.kind.proxy_download"),
        _ => Text("downloads.kind.otherRequest"),
    };
}
