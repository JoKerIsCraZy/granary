using System.Text.Json;
using System.Text.Json.Serialization;
using Granary.Core.Api.Catalog;

namespace Granary.Core.Api.Admin;

public sealed record DeviceAccount(string UserId, string Username, string Email, int DeviceCount, int ProfileCount,
    int OverrideCount, int FlaggedCount);

internal sealed record DeviceAccounts(IReadOnlyList<DeviceAccount> Items, PageInfo? Page, DeviceSummary? Summary);
internal sealed record DeviceSummary(int Accounts, int Devices, int Profiles, int FlaggedDevices, int HdrCapable,
    IReadOnlyList<DeviceKindCount> PlatformKinds, IReadOnlyList<DeviceOverrideCount> OverrideCounts, DeviceActivity Activity);
internal sealed record DeviceKindCount(string Kind, int Devices, int MedianOverrides);
internal sealed record DeviceOverrideCount(int Overrides, int Devices);
internal sealed record DeviceActivity(int Day, int Week, int Month, int Older, int Unknown);

public sealed record DeviceRegistration
{
    public string UserId { get; init; } = "";
    public string Username { get; init; } = "";
    public string Email { get; init; } = "";
    public string DeviceId { get; init; } = "";
    public string DeviceName { get; init; } = "";
    public string DevicePlatform { get; init; } = "";
    public string? ClientVersion { get; init; }
    public string? ClientBuild { get; init; }
    public DateTimeOffset? LastUpdated { get; init; }
    public DateTimeOffset? LastSeenAt { get; init; }
    public int OverrideCount { get; init; }
    public IReadOnlyList<DeviceProfileEntry> Profiles { get; init; } = [];

    /// <summary>Its networks. Only a single device's answer has them; the lists leave them out, so there they are empty.</summary>
    public IReadOnlyList<DeviceLink> Connections { get; init => field = value ?? []; } = [];

    // Deliberately ignore the compatibility "settings" array. Canonical edits live in the account's settings values.
}

public sealed record DeviceProfileEntry(string ProfileId, string ProfileName, int OverrideCount);
public sealed record DeviceLink(string Id, string Connection, DeviceSpeed? Probe, DeviceSpeed? PlaybackSample,
    DeviceLimit? LearnedLimit, DevicePlanSummary? PlanSummary);
public sealed record DeviceSpeed(long Kbps, DateTimeOffset? MeasuredAt, bool LowerBound, string? Transport);
public sealed record DeviceLimit(long Kbps, DateTimeOffset? ExpiresAt);
public sealed record DevicePlanSummary(DateTimeOffset? ReportedAt, JsonElement Diagnostics);

internal sealed record DeviceRegistrations(IReadOnlyList<DeviceRegistration> Items, PageInfo? Page);
internal sealed record StoredDeviceValues(IReadOnlyList<StoredDeviceValue> Items, PageInfo? Page, long Revision);
internal sealed record StoredDeviceValue(string Key, string Scope, string? ProfileId, string? DeviceId, JsonElement Value);
internal sealed record DeviceSettingBody(JsonElement Value);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
[JsonSerializable(typeof(DeviceAccounts))]
[JsonSerializable(typeof(DeviceRegistrations))]
[JsonSerializable(typeof(DeviceRegistration))]
[JsonSerializable(typeof(StoredDeviceValues))]
[JsonSerializable(typeof(StoredDeviceValue))]
[JsonSerializable(typeof(DeviceSettingBody))]
[JsonSerializable(typeof(JsonElement))]
[JsonSerializable(typeof(string))]
internal sealed partial class DeviceAdminJsonContext : JsonSerializerContext;
