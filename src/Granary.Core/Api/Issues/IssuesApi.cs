namespace Granary.Core.Api.Issues;

/// <summary>
/// Reporting issues with titles (docs/api-contract.md, 7.20; silo-server docs/issues-api.md): whether the viewer may, and a
/// new report. While reporting is off, both answer <c>409 capability_disabled</c>; a server without it answers 404.
/// </summary>
public sealed class IssuesApi(SiloHttp http)
{
    public const string StatusPath = "api/v2/issues/status";
    public const string IssuesPath = "api/v2/issues";

    public Task<IssueFeatureStatus> GetStatusAsync(IssueReporter viewer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        var status = IssuesJsonContext.Default.IssueFeatureStatus;
        return viewer.AccountId is { Length: > 0 } account
            ? http.GetAsAccountProfileAsync(viewer.Server, StatusPath, account, viewer.ProfileId, status, cancellationToken)
            : http.GetAsProfileAsync(viewer.Server, StatusPath, viewer.ProfileId, status, cancellationToken);
    }

    /// <summary>Sends one report as the viewer it was written for. Never retried by itself.</summary>
    public Task<IssueReport> CreateAsync(IssueReporter viewer, IssueReportCreate body, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        var json = IssuesJsonContext.Default;
        return viewer.AccountId is { Length: > 0 } account
            ? http.SendAsAccountProfileAsync(HttpMethod.Post, viewer.Server, IssuesPath, account, viewer.ProfileId, body, json.IssueReportCreate,
                json.IssueReport, cancellationToken)
            : http.SendAsProfileAsync(HttpMethod.Post, viewer.Server, IssuesPath, viewer.ProfileId, body, json.IssueReportCreate,
                json.IssueReport, cancellationToken);
    }
}
