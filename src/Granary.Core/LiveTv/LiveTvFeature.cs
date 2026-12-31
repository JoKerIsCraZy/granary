using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api;
using Granary.Core.Api.LiveTv;
using Granary.Core.Auth;
using Granary.Core.Servers;
using Granary.Core.ViewModels;
using Microsoft.Extensions.Logging;

namespace Granary.Core.LiveTv;

/// <summary>
/// Whether the profile has Live TV (<c>GET /api/v2/tv/capabilities</c>): the sidebar's entry shows only then, as on the web.
/// Read once per profile, and again when the server says its guide changed or turns a read down because TV is off. A server
/// without the call (404) has none; after another failure what was known stays, and the next visit tries again once
/// <see cref="RetryAfter"/> passed.
/// </summary>
public sealed partial class LiveTvFeature : ObservableObject
{
    /// <summary>The problem code every Live TV read answers while the server's TV is off.</summary>
    public const string Disabled = "capability_disabled";

    /// <summary>How long a failed read rests before it is tried again.</summary>
    public static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(1);

    private readonly ISessionManager _session;
    private readonly LiveTvApi _api;
    private readonly TimeProvider _time;
    private readonly ILogger<LiveTvFeature> _logger;
    private (string? ServerId, string? ProfileId)? _readFor;
    private (string? ServerId, string? ProfileId)? _asking;
    // The read in flight, which a second caller for the same profile waits for.
    private Task? _reading;
    // A change came while a read was in flight: its answer may be from before it.
    private bool _again;
    private ((string? ServerId, string? ProfileId) Key, DateTimeOffset At)? _failed;

    public LiveTvFeature(ISessionManager session, LiveTvApi api, LiveTvChanges changes, TimeProvider time, ILogger<LiveTvFeature> logger)
    {
        ArgumentNullException.ThrowIfNull(changes);
        _session = session;
        _api = api;
        _time = time;
        _logger = logger;
        changes.Changed += OnChanged;
    }

    /// <summary>The profile has Live TV and at least one channel.</summary>
    [ObservableProperty]
    public partial bool IsAvailable { get; private set; }

    /// <summary>What the server said for the profile; null until it was read.</summary>
    [ObservableProperty]
    public partial TvCapabilities? Capabilities { get; private set; }

    /// <summary>The profile's answer is there, whatever it is.</summary>
    [ObservableProperty]
    public partial bool IsKnown { get; private set; }

    /// <summary>The read a change started, for tests.</summary>
    internal Task Rereading { get; private set; } = Task.CompletedTask;

    /// <summary>Whether a read was turned down because the server's TV is off.</summary>
    public static bool IsDisabled(Exception exception) => exception is SiloApiException { Status: 409, Problem.Code: Disabled };

    /// <summary>Reads what the profile may use, unless it was read; <paramref name="force"/> reads it again.</summary>
    public async Task RefreshAsync(bool force = false, CancellationToken cancellationToken = default)
    {
        if (_session is not { State: SessionState.Ready, ActiveServer: { } server, ProfileId: not null })
        {
            Forget();
            return;
        }
        var key = Key();
        if (_asking == key && _reading is { } reading)
        {
            _again |= force;
            await reading.WaitAsync(cancellationToken);
            return;
        }
        if (_readFor is not null && _readFor != key)
        {
            // Another profile: nothing of the last one's applies.
            Forget();
        }
        // A read that failed after one that did not leaves the older answer, which is asked for again all the same.
        if (!force && (_failed is { } failed && failed.Key == key ? _time.GetUtcNow() - failed.At < RetryAfter : _readFor == key))
        {
            return;
        }
        _asking = key;
        // The read is everyone's: a caller that gives up stops waiting, it does not end the read for the others.
        var read = ReadAsync(server, key);
        _reading = read;
        await read.WaitAsync(cancellationToken);
    }

    private async Task ReadAsync(ServerEntry server, (string? ServerId, string? ProfileId) key)
    {
        try
        {
            do
            {
                _again = false;
                var capabilities = await _api.GetCapabilitiesAsync(server.BaseUri, CancellationToken.None);
                if (Key() != key)
                {
                    return;
                }
                Show(key, capabilities, capabilities.IsAvailable);
            }
            while (_again);
        }
        catch (SiloApiException ex) when (ex.Status == 404)
        {
            _logger.LogInformation("The server has no Live TV");
            if (Key() == key)
            {
                Show(key, null, available: false);
            }
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex))
        {
            _logger.LogWarning(ex, "Could not read whether the profile has Live TV");
            if (Key() == key)
            {
                _failed = (key, _time.GetUtcNow());
            }
        }
        finally
        {
            if (_asking == key)
            {
                _asking = null;
            }
        }
    }

    private void Show((string? ServerId, string? ProfileId) key, TvCapabilities? capabilities, bool available)
    {
        _readFor = key;
        _failed = null;
        Capabilities = capabilities;
        IsAvailable = available;
        IsKnown = true;
    }

    private void Forget()
    {
        _readFor = null;
        IsAvailable = false;
        IsKnown = false;
        Capabilities = null;
    }

    // The profile may have gained its first channel, or lost its last.
    private void OnChanged(object? sender, LiveTvChange change)
    {
        if (change.IsSchedule && (_readFor == Key() || _asking == Key() || _failed?.Key == Key()))
        {
            Rereading = RefreshAsync(force: true);
        }
    }

    private (string? ServerId, string? ProfileId) Key() => (_session.ActiveServer?.Id, _session.ProfileId);
}
