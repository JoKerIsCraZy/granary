using Granary.Core.Api;
using Granary.Core.Api.Issues;
using Granary.Core.Auth;
using Microsoft.Extensions.Logging;

namespace Granary.Core.Issues;

/// <summary>
/// Whether the server takes issue reports from this profile, as the web's <c>useIssueStatus</c> keeps it
/// (<c>hooks/queries/issues.ts</c>): read once per server and profile and again once five minutes old. A server without
/// reporting (404) or with it turned off (<c>409 capability_disabled</c>) reads as off, which hides the whole feature.
/// </summary>
public sealed class IssueReporting
{
    /// <summary>How long a read holds, the web's stale time for the capability.</summary>
    public static readonly TimeSpan FreshFor = TimeSpan.FromMinutes(5);

    private static readonly IssueFeatureStatus Off = new() { State = "disabled" };

    private readonly ISessionManager _session;
    private readonly IssuesApi _api;
    private readonly TimeProvider _time;
    private readonly ILogger<IssueReporting> _logger;
    private Known? _known;

    public IssueReporting(ISessionManager session, IssuesApi api, TimeProvider time, ILogger<IssueReporting> logger)
    {
        _session = session;
        _api = api;
        _time = time;
        _logger = logger;
    }

    /// <summary>Raised when what is known for a server and profile changes.</summary>
    public event EventHandler? Changed;

    /// <summary>What is known for the server and profile on now; null when nothing is.</summary>
    public IssueFeatureStatus? Status => _known is { } known && known.Key == Key() ? known.Status : null;

    /// <summary>
    /// The status for the server and profile on now, read when not known or five minutes old; null when it could not be read.
    /// Nothing escapes but a cancellation: a failed read leaves the feature hidden, and the next asks again.
    /// </summary>
    public async Task<IssueFeatureStatus?> GetAsync(CancellationToken cancellationToken = default)
    {
        var key = Key();
        if (key.ServerId is null || key.ProfileId is null)
        {
            return null;
        }
        if (_known is { } known && known.Key == key && _time.GetUtcNow() - known.At < FreshFor)
        {
            return known.Status;
        }
        try
        {
            return await ReadAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is HttpRequestException or SiloApiException or System.Text.Json.JsonException)
        {
            _logger.LogInformation("The issue reporting status could not be read: {Error}", ex.GetType().Name);
            return null;
        }
    }

    /// <summary>A refusal while reading or answering a report hides a stale offer until the sidebar checks again.</summary>
    internal void InvalidateOffer()
    {
        if (Status?.CanReport == true)
        {
            _known = null;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Reads the status now, as the report dialog does on every opening (the web's <c>refetchOnMount: "always"</c>).
    /// </summary>
    /// <exception cref="HttpRequestException">The server could not be reached.</exception>
    /// <exception cref="SiloApiException">The server refused the read for another reason than reporting being absent or off.</exception>
    public async Task<IssueFeatureStatus> ReadAsync(CancellationToken cancellationToken = default)
    {
        var key = Key();
        if (_session.ActiveServer is not { } server || key.ProfileId is null)
        {
            return Off;
        }
        IssueFeatureStatus status;
        try
        {
            status = await _api.GetStatusAsync(server.BaseUri, cancellationToken);
        }
        catch (SiloApiException ex) when (IsOff(ex))
        {
            status = Off;
        }
        // An answer for a server or profile left meanwhile is not kept.
        if (Key() == key)
        {
            Remember(key, status);
        }
        return status;
    }

    /// <summary>
    /// A report was refused because reporting is off now: the feature hides until a later read says otherwise. The refusal
    /// counts only for the server and profile it was sent as, and only while they are still on.
    /// </summary>
    public void TurnedOff(string? serverId, string? profileId)
    {
        var key = Key();
        if (key.ServerId is not null && key == (serverId, profileId))
        {
            Remember(key, Off);
        }
    }

    /// <summary>Reporting is absent (an older server) or turned off.</summary>
    public static bool IsOff(SiloApiException ex) => ex.Status == 404 || ex.Code == ProblemCodes.CapabilityDisabled;

    private void Remember((string? ServerId, string? ProfileId) key, IssueFeatureStatus status)
    {
        bool changed = _known is not { } known || known.Key != key || known.Status != status;
        _known = new Known(key, status, _time.GetUtcNow());
        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private (string? ServerId, string? ProfileId) Key() =>
        _session.State == SessionState.Ready ? (_session.ActiveServer?.Id, _session.ProfileId) : (null, null);

    private sealed record Known((string? ServerId, string? ProfileId) Key, IssueFeatureStatus Status, DateTimeOffset At);
}
