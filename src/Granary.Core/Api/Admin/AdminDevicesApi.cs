using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Settings;

namespace Granary.Core.Api.Admin;

/// <summary>Follows adminDevices.ts and adminAccountSettings.ts. Owner and acting administrator are different identities.</summary>
public sealed class AdminDevicesApi(SiloHttp http)
{
    private const string Root = "api/v2/admin/devices";
    private const string Settings = "/settings/values";
    private static DeviceAdminJsonContext Json => DeviceAdminJsonContext.Default;

    private Task<T> ReadAsync<T>(AdminActor actor, string path, JsonTypeInfo<T> type, CancellationToken token) =>
        http.GetAsAccountProfileAsync(actor.Server, path, actor.AccountId, actor.ProfileId, type, token);

    private static string Segment(string value) => SiloHttp.PathSegment(value, nameof(value));
    private static string PathFor(DeviceRegistration row) => $"{Root}/{Segment(row.UserId)}/{Segment(row.DeviceId)}";

    internal static bool IsId(string? id) => !string.IsNullOrWhiteSpace(id) && id is not ("." or "..");

    private static void Validate(DeviceRegistration? row)
    {
        if (row is null || !IsId(row.DeviceId) || !IsId(row.UserId) || row.Profiles is null ||
            row.Profiles.Any(p => p is null || !IsId(p.ProfileId)) || row.Connections is null ||
            row.Connections.Any(link => link is null || !IsId(link.Id) || string.IsNullOrEmpty(link.Connection)) || row.OverrideCount < 0)
        {
            throw new JsonException();
        }
    }

    private static string? Next(PageInfo? page)
    {
        if (page is null || page.HasMore == string.IsNullOrWhiteSpace(page.NextCursor))
        {
            throw new JsonException();
        }
        return page.HasMore ? page.NextCursor : null;
    }

    internal async Task<DeviceAccounts> AccountsAsync(AdminActor actor, string? cursor, CancellationToken token)
    {
        var query = new QueryBuilder().Add("limit", 100).Add("cursor", cursor).Add("summary", cursor is null ? "true" : "false");
        var page = await ReadAsync(actor, Root + "/accounts" + query, Json.DeviceAccounts, token).ConfigureAwait(false);
        Next(page.Page);
        if (page.Items is null || page.Items.Any(row => row is null || !IsId(row.UserId)) ||
            (cursor is null && page.Summary is not { PlatformKinds: not null, Activity: not null, OverrideCounts: not null }))
        {
            throw new JsonException();
        }
        if (page.Summary is { } totals &&
            (totals.Devices < 0 || totals.Accounts < 0 || totals.Profiles < 0 || totals.PlatformKinds is null ||
             totals.PlatformKinds.Any(k => k is null || string.IsNullOrWhiteSpace(k.Kind) || k.Devices < 0) ||
             totals.OverrideCounts is null || totals.OverrideCounts.Any(item => item is null || item.Devices < 0 || item.Overrides < 0) ||
             totals.OverrideCounts.Sum(item => (long)item.Devices) > totals.Devices))
        {
            throw new JsonException();
        }
        return page;
    }

    internal async Task<IReadOnlyList<DeviceRegistration>> UserAsync(AdminActor actor, DeviceAccount account, CancellationToken token)
    {
        var page = await ReadAsync(actor, AdminUsersApi.UserPath(account.UserId) + "/devices", Json.DeviceRegistrations, token)
            .ConfigureAwait(false);
        if (page.Items is null || page.Page?.HasMore == true)
        {
            throw new JsonException();
        }
        return page.Items.Select(row =>
        {
            if (row is null || (!string.IsNullOrEmpty(row.UserId) && row.UserId != account.UserId))
            {
                throw new JsonException();
            }
            var device = row with { UserId = account.UserId, Username = account.Username, Email = account.Email };
            Validate(device);
            return device;
        }).OrderByDescending(row => row.LastUpdated).ToArray();
    }

    internal async Task<IReadOnlyList<DeviceRegistration>> FleetAsync(AdminActor actor, CancellationToken token)
    {
        var rows = new List<DeviceRegistration>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        string? cursor = null;
        for (int i = 0; i < 100; i++)
        {
            var query = new QueryBuilder().Add("limit", 200).Add("cursor", cursor);
            var page = await ReadAsync(actor, Root + query, Json.DeviceRegistrations, token).ConfigureAwait(false);
            foreach (var row in page.Items ?? throw new JsonException())
            {
                Validate(row);
                rows.Add(row);
            }
            cursor = Next(page.Page);
            if (cursor is null)
            {
                return rows.DistinctBy(d => (d.UserId, d.DeviceId)).ToArray();
            }
            if (!seen.Add(cursor))
            {
                throw new JsonException();
            }
        }
        throw new JsonException();
    }

    internal async Task<DeviceRegistration> DetailAsync(AdminActor actor, DeviceRegistration row, CancellationToken token)
    {
        var device = await ReadAsync(actor, PathFor(row), Json.DeviceRegistration, token).ConfigureAwait(false);
        Validate(device);
        if (row.UserId != device.UserId || row.DeviceId != device.DeviceId)
        {
            throw new JsonException();
        }
        return device;
    }

    internal Task<SettingsContractCapabilities> CapabilitiesAsync(AdminActor actor, CancellationToken token) =>
        ReadAsync(actor, "api/v2/settings/contract/capabilities", SiloJsonContext.Default.SettingsContractCapabilities, token);

    internal async Task<IReadOnlyList<StoredDeviceValue>> ValuesAsync(AdminActor actor, DeviceRegistration device, CancellationToken token)
    {
        var values = new List<StoredDeviceValue>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        string? cursor = null;
        long? revision = null;
        do
        {
            var query = new QueryBuilder().Add("limit", 200).Add("cursor", cursor);
            var page = await ReadAsync(actor, AdminUsersApi.UserPath(device.UserId) + Settings + query, Json.StoredDeviceValues, token)
                .ConfigureAwait(false);
            if (page.Items is null || (revision is not null && revision != page.Revision))
            {
                throw new JsonException();
            }
            revision = page.Revision;
            // Only keep this device and the higher-level defaults that its profiles can inherit.
            foreach (var entry in page.Items)
            {
                if (entry is null || !IsId(entry.Key) || entry.Value.ValueKind == JsonValueKind.Undefined)
                {
                    throw new JsonException();
                }
                if (entry.Scope == "profile_device" ? entry.DeviceId == device.DeviceId : entry.Scope is "profile" or "profile_client" or "profile_library" or "profile_series")
                {
                    values.Add(entry);
                }
            }
            cursor = Next(page.Page);
            if (cursor is not null && (!seen.Add(cursor) || seen.Count >= 500))
            {
                throw new JsonException();
            }
        }
        while (cursor is not null);
        return values;
    }

    private static string SettingPath(DeviceRegistration device, string profile, string key) =>
        AdminUsersApi.UserPath(device.UserId) + Settings + "/" + Segment(key) +
        new QueryBuilder().Add("scope", "profile_device").Add("profile_id", profile).Add("device_id", device.DeviceId);

    internal async Task<StoredDeviceValue> SaveAsync(AdminActor actor, DeviceRegistration device, string profile,
        string key, JsonElement value, CancellationToken token)
    {
        var stored = await http.SendOnceAsAccountProfileAsync(HttpMethod.Put, actor.Server, SettingPath(device, profile, key),
            actor.AccountId, actor.ProfileId, Json.StoredDeviceValue, token,
            JsonContent.Create(new DeviceSettingBody(value), Json.DeviceSettingBody)).ConfigureAwait(false);
        if (stored.Scope != "profile_device" || stored.DeviceId != device.DeviceId || stored.ProfileId != profile ||
            stored.Key != key || stored.Value.ValueKind == JsonValueKind.Undefined)
        {
            throw new JsonException();
        }
        return stored;
    }

    internal Task ResetAsync(AdminActor actor, DeviceRegistration device, string profile, string key, CancellationToken token) =>
        http.DeleteOnceAsAccountProfileAsync(actor.Server, SettingPath(device, profile, key), actor.AccountId, actor.ProfileId, token);

    internal Task ResetLimitAsync(AdminActor actor, DeviceRegistration device, string link, CancellationToken token) =>
        http.DeleteOnceAsAccountProfileAsync(actor.Server, PathFor(device) + "/connections/" + Segment(link) + "/learned-limit",
            actor.AccountId, actor.ProfileId, token);
}
