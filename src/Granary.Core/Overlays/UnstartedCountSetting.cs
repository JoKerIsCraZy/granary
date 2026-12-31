using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Settings;
using Granary.Core.Auth;
using Granary.Core.ViewModels;
using Microsoft.Extensions.Logging;

namespace Granary.Core.Overlays;

/// <summary>
/// The profile's <c>ui.card_unstarted_episode_counts</c>, as the web's <c>useUnstartedEpisodeCounts</c>: whether the poster of
/// a series or season it has not started shows how many episodes there are. Read for every profile, off until the choice is
/// known and on a server from before the setting (settings contract 34); a change applies at once and is saved for the
/// profile, on every device.
/// </summary>
public sealed partial class UnstartedCountSetting : ObservableObject
{
    public const string Key = "ui.card_unstarted_episode_counts";

    private readonly ISessionManager _session;
    private readonly SettingsApi _settings;
    private readonly IUiDispatcher _dispatcher;
    private readonly ILogger<UnstartedCountSetting> _logger;
    private bool _following;
    private (string? ServerId, string? ProfileId)? _loadedFor;
    // The profile whose choice was last read: a failed read again keeps it, and the switch.
    private (string? ServerId, string? ProfileId)? _readFor;
    private int _loads;
    // Counts the viewer's changes: a read that began before one does not put the old value back.
    private int _edits;
    // What the server has as far as this app knows.
    private bool _confirmed;
    // The saves, one after another, so the server keeps the last change.
    private Task _saves = Task.CompletedTask;

    public UnstartedCountSetting(ISessionManager session, SettingsApi settings, IUiDispatcher dispatcher, ILogger<UnstartedCountSetting> logger)
    {
        _session = session;
        _settings = settings;
        _dispatcher = dispatcher;
        _logger = logger;
    }

    /// <summary>Posters show the count now.</summary>
    [ObservableProperty]
    public partial bool IsOn { get; private set; }

    /// <summary>The profile's choice was read, so the settings can show a switch for it.</summary>
    [ObservableProperty]
    public partial bool IsKnown { get; private set; }

    /// <summary>The last read failed; a choice read before it stays, and may be out of date.</summary>
    [ObservableProperty]
    public partial bool ReadFailed { get; private set; }

    /// <summary>The last change was refused or lost, and went back to what the server has; the next change clears it.</summary>
    [ObservableProperty]
    public partial bool SaveFailed { get; private set; }

    /// <summary>The read or save in flight, for tests.</summary>
    internal Task Working { get; private set; } = Task.CompletedTask;

    /// <summary>Reads the profile's choice, and reads it again for every other profile from then on.</summary>
    public Task StartAsync()
    {
        if (!_following)
        {
            _following = true;
            _session.Changed += OnSessionChanged;
        }
        return Working = LoadIfNewAsync(_saves);
    }

    /// <summary>Reads the choice again, as when the settings page opens: another device may have changed it.</summary>
    public Task RefreshAsync()
    {
        _loadedFor = null;
        return Working = LoadIfNewAsync(_saves);
    }

    /// <summary>Shows the counts, or stops: applied at once, put back as the server has it when refused.</summary>
    public Task SetAsync(bool on)
    {
        if (!IsKnown || on == IsOn || _session is not { State: SessionState.Ready, ActiveServer: { } server, ProfileId: { } profileId })
        {
            return Task.CompletedTask;
        }
        _edits++;
        SaveFailed = false;
        IsOn = on;
        return Working = _saves = SaveInTurnAsync(_saves, server.BaseUri, profileId, on, _edits);
    }

    private async Task SaveInTurnAsync(Task previous, Uri server, string profileId, bool on, int edit)
    {
        var owner = Owner();
        await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        if (edit != _edits || owner != Owner())
        {
            // A later change takes this one's place, or another profile acts.
            return;
        }
        try
        {
            await _settings.SetValueAsProfileAsync(server, Key, Json(on), SettingScopes.Profile, profileId);
            if (owner == Owner())
            {
                _confirmed = on;
            }
        }
        catch (Exception ex) when (ApiFailureText.IsRequestFailure(ex) || ex is ProfileChangedException)
        {
            _logger.LogWarning("Saving the unstarted episode counts failed: {Failure}", ApiFailureText.Describe(ex));
            if (edit != _edits || owner != Owner())
            {
                return;
            }
            SaveFailed = true;
            IsOn = _confirmed;
            // The server may have taken it and only its answer was lost: what it has shows. This save is the last one on its
            // way, so the read does not wait for it.
            _loadedFor = null;
            await LoadIfNewAsync(Task.CompletedTask);
        }
    }

    // The read waits for the saves on their way: the server's answer before one lands would put the old value back.
    private Task LoadIfNewAsync(Task saves)
    {
        var owner = Owner();
        if (_session is not { State: SessionState.Ready, ActiveServer: { } server } || _session.ProfileId is null)
        {
            // Signed out or between profiles: the next profile is read afresh.
            _loadedFor = null;
            Forget();
            return Task.CompletedTask;
        }
        if (_loadedFor == owner)
        {
            return Task.CompletedTask;
        }
        _loadedFor = owner;
        if (_readFor != owner)
        {
            // Another profile's choice is not this one's.
            Forget();
        }
        return LoadAsync(server.BaseUri, owner, ++_loads, saves);
    }

    private void Forget()
    {
        _readFor = null;
        IsOn = IsKnown = ReadFailed = SaveFailed = _confirmed = false;
    }

    private async Task LoadAsync(Uri server, (string? ServerId, string? ProfileId) owner, int load, Task saves)
    {
        // Counted before the wait: a change made during it has its own save, which this read does not wait for.
        int edits = _edits;
        await saves.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        if (load != _loads)
        {
            // A later read is on its way.
            return;
        }
        JsonElement? value = null;
        bool failed = false;
        try
        {
            value = (await _settings.GetEffectiveAsync(server, [Key])).Find(Key);
        }
        catch (SiloApiException ex) when (ex.Status == 422)
        {
            // An older server: its settings contract does not know the choice.
        }
        catch (Exception ex) when (ApiFailureText.IsRequestFailure(ex))
        {
            _logger.LogWarning("Reading the unstarted episode counts failed: {Failure}", ApiFailureText.Describe(ex));
            failed = true;
        }
        if (load != _loads || Owner() != owner)
        {
            return;
        }
        ReadFailed = failed;
        if (failed)
        {
            // The next refresh, or the next profile, reads again.
            _loadedFor = null;
            return;
        }
        _readFor = owner;
        IsKnown = value is { ValueKind: JsonValueKind.True or JsonValueKind.False };
        if (edits == _edits)
        {
            IsOn = _confirmed = value is { ValueKind: JsonValueKind.True };
        }
    }

    private static JsonElement Json(bool value)
    {
        using var document = JsonDocument.Parse(value ? "true" : "false");
        return document.RootElement.Clone();
    }

    private (string? ServerId, string? ProfileId) Owner() => (_session.ActiveServer?.Id, _session.ProfileId);

    // Changed can come from a background thread (a sign-out by the authentication handler).
    private void OnSessionChanged(object? sender, EventArgs e) => _dispatcher.Post(() => Working = LoadIfNewAsync(_saves));
}
