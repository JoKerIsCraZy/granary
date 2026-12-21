using System.Net;
using System.Net.Http.Headers;
using Granary.Core.Api.Admin;
using Granary.Core.Api.Issues;
using Granary.Core.Api.Profiles;
using Granary.Core.Auth;
using Granary.Core.Issues;
using Granary.Core.ViewModels.Admin;
using Granary.Core.ViewModels.Issues;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;

namespace Granary.Tests.Issues;

internal sealed class IssueQueueFixture
{
    internal const string Mine = "api/v2/issues";
    internal const string Reports = Mine + "/r1";
    internal const string Queue = "api/v2/admin/issues";
    internal const string AdminDetail = Queue + "/i1";
    internal const string Allowed = """{"state":"available","allowed":true,"comments_supported":true}""";
    internal const string ViewerRow = """
        {"id":"r1","issue_id":"i1","status":"open","category":"audio","target":{"kind":"episode","content_id":"42",
        "series_id":"12","season_number":2,"episode_number":3,"title":"Moon","episode_title":"Phases"},"description":"Faint audio",
        "position_ms":754000,"version":{"file_id":"8","label":"2160p"},"playback_attached":true,
        "created_at":"2026-03-04T14:00:00Z","updated_at":"2026-03-05T14:00:00Z","comments_shared_with_tracker":true,
        "activity":[{"id":"a1","kind":"comment","author":"admin","author_name":"Sam","body":"Try now."}]}
        """;
    internal const string AdminRow = """
        {"id":"i1","etag":"body-only","status":"open","category":"audio","report_count":2,"latest_description":"Too quiet",
        "target":{"kind":"movie","content_id":"42","title":"Moon","year":2009},"version":{"file_id":"8","label":"2160p"},
        "reports":[{"id":"r1","reporter_name":"Lee","description":"Faint audio","position_ms":56000,
        "playback_context":{"client_name":"Granary","play_method":"remux","ended":true,
        "subtitle":{"language":"de","codec":"subrip","format":"vtt"}},"client_observations":{"dropped_frames":4}},
        {"id":"r2","reporter_name":"Alex","description":"Too quiet"}],
        "activity":[{"kind":"comment","body":"Waiting","author":"admin","audience":"report","report_id":"r2","relay_state":"pending"}],
        "tracker":{"state":"failed","external_id":"8","external_url":"https://bugs.example/issues/8","last_error":"Offline"}}
        """;

    public ScriptedSilo Silo { get; } = new();
    public LogSink Logs { get; } = new();
    public FakeSessionManager Session { get; } = new()
    {
        State = SessionState.Ready,
        ActiveServer = ScriptedSilo.Server,
        Account = new("5", "alex", "", "user", [], true, false, null),
        ProfileId = "7",
    };
    public FakeConfirmation Confirmation { get; } = new();
    public RecordingNavigation Navigation { get; } = new();
    public IssueReporting Reporting { get; }

    public IssueQueueFixture()
    {
        Reporting = new IssueReporting(Session, new IssuesApi(Silo.Http), new ManualTimeProvider(), Logs.For<IssueReporting>());
        Silo.On(HttpMethod.Get, Mine + "/status", Ok(Allowed));
        Silo.On(HttpMethod.Get, Mine, Ok(List(ViewerRow)));
        Silo.On(HttpMethod.Get, Reports, Ok(ViewerRow));
        Silo.On(HttpMethod.Get, "api/v2/profiles", Ok("""{"items":[{"id":"7","is_primary":true}]}"""));
        Silo.On(HttpMethod.Get, Queue + "/counts", Ok("""{"enabled":true,"open":2,"resolved":1,"dismissed":0}"""));
        Silo.On(HttpMethod.Get, Queue, Ok(List(AdminRow)));
        Silo.On(HttpMethod.Get, AdminDetail, Versioned(AdminRow));
    }

    public MyIssuesViewModel Viewer() =>
        new(Session, new ImmediateDispatcher(), Navigation, Confirmation, Reporting, new IssueInboxApi(Silo.Http), Logs.For<MyIssuesViewModel>());

    public AdminIssuesViewModel Admin(bool admin = true)
    {
        if (admin)
        {
            Session.Account = Session.Account! with { Role = "admin" };
        }
        var permissions = new AccountPermissions(Session, new ProfilesApi(Silo.Http), Logs.For<AccountPermissions>());
        return new AdminIssuesViewModel(Session, new ImmediateDispatcher(), Navigation, Confirmation, permissions,
            new AdminIssuesApi(Silo.Http), Logs.For<AdminIssuesViewModel>());
    }

    public static string List(string row) => """{"items":[""" + row + """],"page":{"has_more":false}}""";

    public static Func<Task<HttpResponseMessage>> Ok(string body) => ScriptedSilo.Json(HttpStatusCode.OK, body);

    public static Func<Task<HttpResponseMessage>> Versioned(string body, string etag = "v7") => async () =>
    {
        var result = await Ok(body)();
        result.Headers.ETag = new EntityTagHeaderValue("\"" + etag + "\"");
        return result;
    };
}
