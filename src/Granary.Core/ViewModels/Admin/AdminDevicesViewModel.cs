using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Admin;
using Granary.Core.Api.Settings;
using Granary.Core.Auth;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

/// <summary>Accounts load one page at a time. Cross-account search and facets use the complete device roster.</summary>
public sealed partial class AdminDevicesViewModel(ISessionManager session, IUiDispatcher ui, AdminDevicesApi api, TimeProvider time)
    : AdminPageModel(session, ui)
{
    private readonly List<DeviceAccount> _accounts = [];
    private readonly HashSet<string> _cursors = new(StringComparer.Ordinal);
    private readonly HashSet<string> _expanded = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<DeviceRegistration>> _loaded = new(StringComparer.Ordinal);
    private readonly List<StoredDeviceValue> _values = [];
    private DeviceSummary? _summary;
    private string? _next;
    private IReadOnlyList<DeviceRegistration>? _fleet;
    private int _revision;

    [ObservableProperty]
    public partial DeviceFilter Filter { get; private set; } = new();

    [ObservableProperty]
    public partial DeviceTotals Totals { get; private set; } = DeviceFleet.Totals([]);

    [ObservableProperty]
    public partial DeviceTotals Facets { get; private set; } = DeviceFleet.Totals([]);

    [ObservableProperty]
    public partial IReadOnlyList<DeviceGroup> Groups { get; private set; } = [];

    [ObservableProperty]
    public partial bool More { get; private set; }

    [ObservableProperty]
    public partial DeviceRegistration? Selected { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<DeviceProfileEntry> Profiles { get; private set; } = [];

    [ObservableProperty]
    public partial string ProfileId { get; private set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<DeviceSettingRow> Settings { get; private set; } = [];

    [ObservableProperty]
    public partial bool ShowAll { get; private set; } = true;

    public IReadOnlyList<DeviceSettingRow> Overrides => Settings.Where(r => r.Overridden).ToArray();
    public RegisteredDevice? CurrentRow => Selected is { } device ? Groups.SelectMany(g => g.Devices)
        .FirstOrDefault(r => Same(r.Device, device)) : null;

    protected override void Clear()
    {
        Filter = new();
        ClearList();
    }

    private void ClearDetail()
    {
        Selected = null;
        _revision = 0;
        ProfileId = "";
        _values.Clear();
        Profiles = [];
        Settings = [];
    }

    private void ClearList()
    {
        ClearDetail();
        _accounts.Clear();
        _loaded.Clear();
        _cursors.Clear();
        _expanded.Clear();
        _summary = null;
        _fleet = null;
        _next = null;
        More = false;
        Totals = Facets = DeviceFleet.Totals([]);
        Groups = [];
    }

    protected override async Task ReadAsync(AdminActor actor, CancellationToken token)
    {
        ClearList();
        if (Filter.ByAccount)
        {
            try
            {
                await PageAsync(actor, token);
            }
            catch (Exception ex) when (LibraryErrors.IsExpected(ex) && ex is not SiloApiException { Status: 401 or 403 }
                && ex is not OperationCanceledException && Live(token))
            {
                // Versions before the account summary still support the complete metadata route.
                _summary = null;
            }
            if (!Live(token))
            {
                return;
            }
            if (_summary is not null)
            {
                if (_summary.Accounts == 1 && _accounts.Count == 1)
                {
                    await ExpandAsync(actor, _accounts[0], token);
                }
                return;
            }
        }
        var all = await api.FleetAsync(actor, token);
        if (Live(token))
        {
            _fleet = all;
            Present(openMatches: true);
        }
    }

    private async Task PageAsync(AdminActor actor, CancellationToken token)
    {
        var data = await api.AccountsAsync(actor, _next, token);
        if (!Live(token))
        {
            return;
        }
        string? cursor = data.Page is { HasMore: true } page ? page.NextCursor : null;
        if (cursor is not null && !_cursors.Add(cursor))
        {
            throw new JsonException();
        }
        _summary ??= data.Summary;
        _accounts.AddRange(data.Items.Where(item => !_accounts.Any(a => a.UserId == item.UserId)).DistinctBy(a => a.UserId).ToArray());
        _next = cursor;
        Present();
    }

    public Task MoreAsync() => More ? ExecuteAsync(PageAsync) : Task.CompletedTask;

    public Task FilterAsync(DeviceFilter filter) => ExecuteAsync(async (actor, token) =>
    {
        if (_fleet is null && (!filter.ByAccount || _summary is null))
        {
            var all = await api.FleetAsync(actor, token);
            if (!Live(token))
            {
                return;
            }
            _fleet = all;
        }
        if (filter.GroupBy != Filter.GroupBy || filter.ByAccount != Filter.ByAccount)
        {
            _expanded.Clear();
        }
        if (filter.OverridesOnly != Filter.OverridesOnly)
        {
            ShowAll = !filter.OverridesOnly || Overrides.Count == 0;
        }
        Filter = filter;
        Present(openMatches: true);
    });

    private void Present(bool openMatches = false)
    {
        var now = time.GetUtcNow();
        if (Filter.ByAccount && _summary is not null)
        {
            Totals = Facets = DeviceFleet.Totals(_summary);
            More = _next is not null;
            Groups = _accounts.Select(a => new DeviceGroup(a.UserId, DeviceFleet.UserLabel(a.Username, a.Email, a.UserId),
                a.UserId, a.DeviceCount, a.ProfileCount, a.OverrideCount, a.FlaggedCount, _expanded.Contains(a.UserId),
                DeviceFleet.Register(_loaded.GetValueOrDefault(a.UserId) ?? [], now, _summary))).ToArray();
            return;
        }
        More = false;
        var all = DeviceFleet.Register(_fleet ?? [], now);
        Totals = DeviceFleet.Totals(all);
        var scoped = Filter.OverridesOnly ? all.Where(r => r.Device.OverrideCount > 0).ToArray() : all;
        Facets = Filter.OverridesOnly ? DeviceFleet.Totals(scoped) : Totals;
        var groups = DeviceFleet.Groups(scoped.Where(Filter.Matches), Filter.GroupBy, _expanded);
        if (openMatches && (groups.Count == 1 || Filter with { GroupBy = "user" } is { ByAccount: false }))
        {
            _expanded.UnionWith(groups.Select(g => g.Key));
            groups = groups.Select(g => g with { Expanded = true }).ToArray();
        }
        Groups = groups;
    }

    public Task ToggleAsync(DeviceGroup group)
    {
        if (!Ready || !Groups.Contains(group))
        {
            return Task.CompletedTask;
        }
        if (!_expanded.Remove(group.Key))
        {
            if (Filter.ByAccount && _summary is not null && !_loaded.ContainsKey(group.Key))
            {
                return ExecuteAsync((actor, token) => ExpandAsync(actor, _accounts.First(a => a.UserId == group.Key), token));
            }
            _expanded.Add(group.Key);
        }
        Present();
        return Task.CompletedTask;
    }

    private async Task ExpandAsync(AdminActor actor, DeviceAccount account, CancellationToken token)
    {
        var devices = await api.UserAsync(actor, account, token);
        if (!Live(token))
        {
            return;
        }
        _loaded[account.UserId] = devices;
        _expanded.Add(account.UserId);
        Present();
    }

    public Task SelectAsync(RegisteredDevice row)
    {
        if (!Groups.Any(g => g.Devices.Contains(row)))
        {
            return Task.CompletedTask;
        }
        return ExecuteAsync(async (actor, token) =>
        {
            ClearDetail();
            var detail = await api.DetailAsync(actor, row.Device, token);
            if (!Live(token))
            {
                return;
            }
            Selected = detail;
            var capabilities = await api.CapabilitiesAsync(actor, token);
            if (capabilities.ApiVersion != SettingsApi.ApiVersion || capabilities.ManifestRevision < 1)
            {
                throw new JsonException();
            }
            var values = await api.ValuesAsync(actor, detail, token);
            if (!Live(token))
            {
                return;
            }
            _revision = capabilities.ManifestRevision;
            _values.AddRange(values);
            Profiles = detail.Profiles.Concat(values.Where(v => v.Scope == "profile_device" && AdminDevicesApi.IsId(v.ProfileId))
                .Select(v => new DeviceProfileEntry(v.ProfileId!, v.ProfileId!, 0))).DistinctBy(p => p.ProfileId).ToArray();
            ProfileId = Profiles.FirstOrDefault()?.ProfileId ?? "";
            ShowAll = !Filter.OverridesOnly;
            ReadProfile();
        }, AppText.Get("web.admin.devices.detail.loadErrorTitle"));
    }

    public void ChooseProfile(string id)
    {
        if (!Ready || !Profiles.Any(p => p.ProfileId == id))
        {
            return;
        }
        ProfileId = id;
        ReadProfile();
    }

    public void SetScope(bool all)
    {
        if (Ready)
        {
            ShowAll = all || Overrides.Count == 0;
        }
    }

    private void ReadProfile()
    {
        var profile = Profiles.FirstOrDefault(p => p.ProfileId == ProfileId);
        Settings = Selected is not null && profile is not null
            ? DeviceSettingRow.For(Selected, profile, _revision, _values, time.GetUtcNow()) : [];
        if (Overrides.Count == 0)
        {
            ShowAll = true;
        }
        OnPropertyChanged(nameof(Overrides));
    }

    private bool CurrentSetting(DeviceSettingRow row) => Ready && ProfileId == row.ProfileId &&
        Settings.Any(s => ReferenceEquals(s, row));

    public Task SaveAsync(DeviceSettingRow row, string input)
    {
        if (Selected is not { } device || !CurrentSetting(row))
        {
            return Task.CompletedTask;
        }
        if (row.Definition is null || !row.Definition.TryValue(input, out var value))
        {
            Notify(AppText.Get("web.admin.common.users.deviceOverrideSaveFailed"), error: true);
            return Task.CompletedTask;
        }
        return ExecuteAsync(async (actor, token) =>
        {
            var saved = await api.SaveAsync(actor, device, row.ProfileId, row.Key, value, token);
            if (!Live(token))
            {
                return;
            }
            Forget(row.Key);
            _values.Add(saved);
            Notify(AppText.Get("web.admin.common.users.deviceOverrideUpdated"));
            await UpdateCountsAsync(actor, token);
        }, AppText.Get("web.admin.common.users.deviceOverrideSaveFailed"));
    }

    public Task ResetAsync(DeviceSettingRow row) => Selected is { } device && CurrentSetting(row) && row.Overridden
        ? ResetKeysAsync(device, [row.Key]) : Task.CompletedTask;

    public Task ResetProfileAsync(DeviceRegistration device, string profile) => Ready && ReferenceEquals(Selected, device) &&
        ProfileId == profile && Overrides.Count > 0 ? ResetKeysAsync(device, Overrides.Select(s => s.Key).ToArray()) : Task.CompletedTask;

    private Task ResetKeysAsync(DeviceRegistration device, IReadOnlyList<string> keys) => ExecuteAsync(async (actor, token) =>
    {
        int removed = 0;
        try
        {
            foreach (string key in keys)
            {
                if (!Live(token))
                {
                    return;
                }
                await api.ResetAsync(actor, device, ProfileId, key, token);
                if (!Live(token))
                {
                    return;
                }
                Forget(key);
                removed++;
            }
            Notify(AppText.Get("web.admin.common.users.deviceOverrideReset"));
        }
        finally
        {
            // Silo has one delete per key. Keep successful removals even if a later delete failed.
            if (removed > 0 && Live(token))
            {
                await UpdateCountsAsync(actor, token);
            }
        }
    }, AppText.Get("web.admin.common.users.deviceOverrideResetFailed"));

    private void Forget(string key) => _values.RemoveAll(v => v.Scope == "profile_device" && v.DeviceId == Selected?.DeviceId
        && v.ProfileId == ProfileId && v.Key == key);

    private static bool Same(DeviceRegistration a, DeviceRegistration b) => a.UserId == b.UserId && a.DeviceId == b.DeviceId;

    private async Task UpdateCountsAsync(AdminActor actor, CancellationToken token)
    {
        if (Selected is not { } previous)
        {
            return;
        }
        int count = _values.Count(v => v.Scope == "profile_device" && v.DeviceId == previous.DeviceId);
        Profiles = Profiles.Select(p => p with { OverrideCount = _values.Count(v => v.Scope == "profile_device" && v.ProfileId == p.ProfileId) }).ToArray();
        var updated = previous with { Profiles = Profiles, OverrideCount = count, LastUpdated = time.GetUtcNow() };
        Selected = updated;
        if (_fleet is not null)
        {
            _fleet = _fleet.Select(r => Same(r, updated) ? updated : r).ToArray();
        }
        if (_loaded.TryGetValue(updated.UserId, out var cached))
        {
            _loaded[updated.UserId] = cached.Select(r => Same(r, updated) ? updated : r).ToArray();
        }
        ReadProfile();

        // The platform median, stale flags and account totals all depend on this update. Compute them together
        // when the whole roster is in memory. For a partial roster re-read the visible account pages with a new
        // summary, keeping the expanded rows and the current profile open.
        if (_fleet is null && _summary is { } previousSummary && previousSummary.Accounts == _loaded.Count &&
            previousSummary.Devices == _loaded.Values.Sum(devices => (long)devices.Count))
        {
            _fleet = _loaded.Values.SelectMany(devices => devices).ToArray();
        }
        if (_fleet is not null)
        {
            _summary = null;
            Present();
            return;
        }

        int visiblePages = Math.Max(1, _cursors.Count + (_next is null ? 1 : 0));
        _accounts.Clear();
        _cursors.Clear();
        _next = null;
        _summary = null;
        try
        {
            for (int i = 0; i < visiblePages && Live(token); i++)
            {
                await PageAsync(actor, token);
                if (_next is null)
                {
                    break;
                }
            }
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex) && ex is not SiloApiException { Status: 401 or 403 } && Live(token))
        {
            // The command succeeded. Never imply the write should be retried because its follow-up GET failed.
            if (_summary is null)
            {
                Groups = [];
                More = false;
                Totals = Facets = DeviceFleet.Totals([]);
            }
            Notify(AppText.Get("web.admin.devices.detail.loadErrorTitle"), error: true);
        }
    }

    public Task ResetLimitAsync(DeviceLink link) => Selected is { } device && link.LearnedLimit is not null &&
        device.Connections.Any(c => ReferenceEquals(c, link)) ? ExecuteAsync(async (actor, token) =>
        {
            await api.ResetLimitAsync(actor, device, link.Id, token);
            if (Live(token))
            {
                Selected = device with
                {
                    Connections = device.Connections.Select(c => c.Id == link.Id ? c with { LearnedLimit = null } : c).ToArray(),
                };
            }
        }) : Task.CompletedTask;
}
