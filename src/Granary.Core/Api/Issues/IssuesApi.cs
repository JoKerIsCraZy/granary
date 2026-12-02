namespace Granary.Core.Api.Issues;

/// <summary>
/// Reporting issues with titles (docs/api-contract.md, 7.20; silo-server docs/issues-api.md): whether the viewer may, and a
/// new report. While reporting is off, both answer <c>409 capability_disabled</c>; a server without it answers 404.
/// </summary>
public sealed class IssuesApi(SiloHttp http)
{
    public const string StatusPath = "api/v2/issues/status";
    public const string IssuesPath = "api/v2/issues";

    public Task<IssueFeatureStatus> GetStatusAsync(Uri server, CancellationToken cancellationToken = default) =>
        http.GetAsync(server, StatusPath, SiloAuth.Profile, IssuesJsonContext.Default.IssueFeatureStatus, cancellationToken);

    /// <summary>Sends one report as <paramref name="profileId"/>, the profile it was written for. Never retried by itself.</summary>
    public Task<IssueReport> CreateAsync(Uri server, string profileId, IssueReportCreate body, CancellationToken cancellationToken = default) =>
        http.SendAsProfileAsync(HttpMethod.Post, server, IssuesPath, profileId, body, IssuesJsonContext.Default.IssueReportCreate,
            IssuesJsonContext.Default.IssueReport, cancellationToken);
}
