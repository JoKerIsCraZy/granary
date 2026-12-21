using Granary.Core.Api.Admin;
using Granary.Core.Auth;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

public enum ActivitySort { Media, Username, Method, Bitrate, Node, Started }

// LiveActivityTab.tsx chooses a layout from the initial count, then keeps it through filtering and polling.
public sealed partial class AdminActivityViewModel
{
    private bool _insights;
    private int _liveRevision;
    private CancellationTokenSource? _console;
    public void UseInsights() => _insights = true;

    public void ShowLive(IReadOnlyList<AdminPlaybackSession> sessions)
    {
        if (!_insights || _run.IsCancellationRequested || _session.State != SessionState.Ready ||
            _session.Account?.IsAdmin != true || _session.ActiveServer is not { } server || !Equals(_loadedFor, Key()))
        {
            return;
        }
        // A replace event received after the periodic GET began is the newer snapshot.
        _liveRevision++;
        Show(sessions, server.BaseUri);
        _sidebar.Show(null, sessions.Count);
        _updatedAt = _time.GetUtcNow();
    }

    public async Task<string[]?> ConsoleAsync(AdminSessionRow row)
    {
        if (!_insights || _session.State != SessionState.Ready || _session.Account?.IsAdmin != true ||
            AdminActors.Of(_session) is not { } actor || !Equals(_loadedFor, Key()) || _run.IsCancellationRequested ||
            _rows.GetValueOrDefault(row.SessionId) != row)
        {
            return null;
        }
        _console?.Cancel();
        _console?.Dispose();
        _console = new CancellationTokenSource();
        var token = _console.Token;
        try
        {
            var result = await _admin.FfmpegAsync(actor, row.SessionId, token);
            if (token.IsCancellationRequested || AdminActors.Of(_session) != actor ||
                _session.Account?.IsAdmin != true || _rows.GetValueOrDefault(row.SessionId) != row)
            {
                return null;
            }
            return [.. (result.Entries ?? []).Take(12).Select(entry =>
            {
                string? Attribute(string key) => entry.Attrs?[key] is System.Text.Json.Nodes.JsonValue v && v.ToString() is { Length: > 0 } text && text != "-"
                    ? text : null;
                string prefix = entry.Timestamp is { } at ? DateText.Time(TimeZoneInfo.ConvertTime(at, _time.LocalTimeZone).DateTime) + "   " : "";
                return prefix + (Attribute("ffmpeg_line") ?? Attribute("ffmpeg_event") ?? entry.Message ?? AdminText.None);
            })];
        }
        catch (Exception ex) when (token.IsCancellationRequested || AdminFailures.IsExpected(ex))
        {
            return null;
        }
    }

    public bool PreferCards => _rows.Count <= 8;

    // As live-activity-view in LiveActivityTab.tsx, remember an explicit choice on this device only.
    private static string LayoutFile => Path.Combine(AppPaths.DataDirectory, "insights-activity-layout.txt");

    public static bool? ReadLayout()
    {
        try
        {
            return File.ReadAllText(LayoutFile) switch { "cards" => true, "table" => false, _ => null };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static void SaveLayout(bool cards)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.DataDirectory);
            File.WriteAllText(LayoutFile, cards ? "cards" : "table");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A read-only profile can still switch layouts for this view.
        }
    }

    public ActivitySort Order { get; private set; } = ActivitySort.Started;
    public bool Descending { get; private set; } = true;

    public string LiveSummary
    {
        get
        {
            var rows = _rows.Values;
            var parts = new List<string> { SubtitleText };
            int transcodes = rows.Count(row => row.Method == "transcode");
            long rate = rows.Sum(row => (long)(row.Session.StreamBitrateKbps ?? 0));
            int remote = rows.Count(row => row.Session.StreamLocation == "remote");
            int paused = rows.Count(row => row.IsPaused);
            if (transcodes > 0)
            {
                parts.Add(AppText.Get("web.admin.activity.summary.videoTranscodes",
                    ("count", transcodes), ("count_text", AdminText.Count(transcodes))));
            }
            if (rate > 0)
            {
                parts.Add(AppText.Get("web.admin.activity.summary.bandwidth", ("rate", AdminSessionText.Bitrate((int)Math.Min(int.MaxValue, rate)))));
            }
            if (remote > 0)
            {
                parts.Add(AppText.Get("web.admin.activity.summary.remote", ("count_text", AdminText.Count(remote))));
            }
            if (paused > 0)
            {
                parts.Add(AppText.Get("web.admin.activity.summary.paused", ("count_text", AdminText.Count(paused))));
            }
            return string.Join(" · ", parts);
        }
    }

    public void Sort(ActivitySort field)
    {
        Descending = field == Order ? !Descending : field is ActivitySort.Started or ActivitySort.Bitrate;
        Order = field;
        ShowStreams();
    }

    private IEnumerable<AdminSessionRow> Ordered(IEnumerable<AdminSessionRow> rows)
    {
        IOrderedEnumerable<AdminSessionRow> By<T>(Func<AdminSessionRow, T> key, IComparer<T>? comparer = null) =>
            Descending ? rows.OrderByDescending(key, comparer) : rows.OrderBy(key, comparer);

        var names = StringComparer.Create(AppText.Language.Culture, ignoreCase: true);
        return Order switch
        {
            ActivitySort.Media => By(r => r.Title, names),
            ActivitySort.Username => By(r => r.Username, names),
            ActivitySort.Method => By(r => AdminPlayMethod.Rank(r.Method)),
            ActivitySort.Bitrate => By(r => r.Session.StreamBitrateKbps ?? 0),
            ActivitySort.Node => By(r => r.Route, names),
            _ => By(r => r.Session.StartedAt),
        };
    }
}
