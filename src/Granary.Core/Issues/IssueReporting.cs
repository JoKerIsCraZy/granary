using Granary.Core.Api;
using Granary.Core.Api.Issues;
using Granary.Core.Auth;
using Microsoft.Extensions.Logging;

namespace Granary.Core.Issues;

/// <summary>
/// Whether the server takes issue reports from this profile, as the web's <c>useIssueStatus</c> keeps it
/// (<c>hooks/queries/issues.ts</c>): read per server, account and profile, and again once five minutes old. A server without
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
    private int _latestRead;

    public IssueReporting(ISessionManager session, IssuesApi api, TimeProvider time, ILogger<IssueReporting> logger)
    {
        _session = session;
        _api = api;
        _time = time;
        _logger = logger;
    }

    /// <summary>Raised when what is known for the viewer changes.</summary>
    public event EventHandler? Changed;

    /// <summary>What is known for the current viewer, or null before a successful read.</summary>
    public IssueFeatureStatus? Status => _known is { } known && known.Key == Key() ? known.Status : null;

    /// <summary>
    /// The status for the server and profile on now, read when not known or five minutes old; null when it could not be read.
    /// Nothing escapes but a cancellation: a failed read leaves the feature hidden, and the next asks again.
    /// </summary>
    public async Task<IssueFeatureStatus?> GetAsync(CancellationToken cancellationToken = default)
    {
        if (Key() is not { } key)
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
        if (Key() is not { } key)
        {
            return Off;
        }
        int read = ++_latestRead;
        IssueFeatureStatus status;
        try
        {
            status = await _api.GetStatusAsync(key, cancellationToken);
        }
        catch (ProfileChangedException)
        {
            // The handler refused the read. A changed sign-in says nothing about either viewer's permission.
            return Off;
        }
        catch (SiloApiException ex) when (IsOff(ex))
        {
            status = Off;
        }
        // An answer for a server or profile left meanwhile is not kept.
        if (Key() != key)
        {
            return Off;
        }
        // A newer read or a refusal came meanwhile, say while a cancelled dialog's read was on its way. What that one said counts,
        // also for the reader of this one. While it is still on its way, this answer is the newest.
        if (read != _latestRead)
        {
            return _known is { } newer && newer.Key == key && newer.Read > read ? newer.Status : status;
        }
        Remember(key, status, read);
        return status;
    }

    /// <summary>
    /// A report was refused because reporting is off now: the feature hides until a later read says otherwise. The refusal
    /// counts only for the server and profile it was sent as, and only while they are still on.
    /// </summary>
    public void TurnedOff(IssueReporter viewer)
    {
        if (viewer == Key())
        {
            Remember(viewer, Off, ++_latestRead);
        }
    }

    /// <summary>Reporting is absent (an older server) or turned off.</summary>
    public static bool IsOff(SiloApiException ex) => ex.Status == 404 || ex.Code == ProblemCodes.CapabilityDisabled;

    private void Remember(IssueReporter key, IssueFeatureStatus status, int read)
    {
        bool changed = _known is not { } known || known.Key != key || known.Status != status;
        _known = new Known(key, status, _time.GetUtcNow(), read);
        if (changed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private IssueReporter? Key() => IssueReporter.Of(_session);

    private sealed record Known(IssueReporter Key, IssueFeatureStatus Status, DateTimeOffset At, int Read);
}
