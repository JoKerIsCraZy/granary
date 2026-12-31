using System.Net.Http.Json;
using System.Text.Json;
using Granary.Core.Api.Catalog;

namespace Granary.Core.Api.Admin;

/// <summary>Visible scheduled tasks, as the web's hooks/queries/admin/tasks.ts. Only Activity includes hidden jobs.</summary>
public sealed class AdminTasksApi(SiloHttp http)
{
    private const string Root = "api/v2/admin/tasks";

    private static string Path(string key) => Root + "/" + SiloHttp.PathSegment(key, nameof(key));

    internal Task<AdminTaskCollection> ListAsync(AdminActor actor, CancellationToken token) =>
        http.GetAsAccountProfileAsync(actor.Server, Root, actor.AccountId, actor.ProfileId, AdminJsonContext.Default.AdminTaskCollection, token);

    internal Task<AdminTask> GetAsync(AdminActor actor, string key, CancellationToken token) =>
        http.GetAsAccountProfileAsync(actor.Server, Path(key), actor.AccountId, actor.ProfileId, TasksJsonContext.Default.AdminTask, token);

    internal Task<AdminTask> RunAsync(AdminActor actor, string key, bool cancel, CancellationToken token) =>
        http.SendOnceAsAccountProfileAsync(HttpMethod.Post, actor.Server, Path(key) + (cancel ? "/cancel" : "/run"),
            actor.AccountId, actor.ProfileId, TasksJsonContext.Default.AdminTask, token);

    internal Task<TaskMetrics> MetricsAsync(AdminActor actor, CancellationToken token) =>
        http.GetAsAccountProfileAsync(actor.Server, Root + "/refresh_metadata/metrics",
            actor.AccountId, actor.ProfileId, TasksJsonContext.Default.TaskMetrics, token);

    internal Task<TaskExecutions> HistoryAsync(AdminActor actor, string key, string? cursor, CancellationToken token) =>
        http.GetAsAccountProfileAsync(actor.Server, Path(key) + "/history" + new QueryBuilder().Add("limit", 20).Add("cursor", cursor),
            actor.AccountId, actor.ProfileId, TasksJsonContext.Default.TaskExecutions, token);

    internal async Task<Versioned<TaskSchedule>> ScheduleAsync(AdminActor actor, string key, CancellationToken token)
    {
        var result = await http.GetVersionedAsAccountProfileAsync(actor.Server, Path(key) + "/triggers", actor.AccountId, actor.ProfileId,
            TasksJsonContext.Default.TaskSchedule, token).ConfigureAwait(false);
        if (result.Version is "*" || result.Version.StartsWith("W/", StringComparison.OrdinalIgnoreCase)
            || result.Value.TaskKey != key || result.Value.Triggers is not { Count: <= 32 } triggers
            || triggers.Any(t => t is null || !t.Valid))
        {
            throw new JsonException();
        }
        return result;
    }

    internal Task<TaskSchedule> SaveAsync(AdminActor actor, string key, string version, IReadOnlyList<TaskTrigger> triggers, CancellationToken token) =>
        http.SendOnceAsAccountProfileAsync(HttpMethod.Put, actor.Server, Path(key) + "/triggers", actor.AccountId, actor.ProfileId,
            TasksJsonContext.Default.TaskSchedule, token, JsonContent.Create(new TaskScheduleBody(triggers), TasksJsonContext.Default.TaskScheduleBody), version);
}
