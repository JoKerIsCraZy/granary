using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Granary.Core.Api.Admin;

/// <summary>The wire format of <see cref="SiloJsonContext"/> for the models of <see cref="AdminApi"/>.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    PropertyNameCaseInsensitive = false)]
[JsonSerializable(typeof(AdminInsightsCapabilities))]
[JsonSerializable(typeof(AdminProblemsReport))]
[JsonSerializable(typeof(AdminDashboardStats))]
[JsonSerializable(typeof(AdminServerStatus))]
[JsonSerializable(typeof(AdminBuildInfo))]
[JsonSerializable(typeof(AdminNodeCollection))]
[JsonSerializable(typeof(AdminPlaybackSessionCollection))]
[JsonSerializable(typeof(AdminDashboardTimeseries))]
[JsonSerializable(typeof(AdminDashboardPlaybackActivity))]
[JsonSerializable(typeof(AdminDashboardTopActivity))]
[JsonSerializable(typeof(AdminUserCollection))]
[JsonSerializable(typeof(AdminLibraryCollection))]
[JsonSerializable(typeof(AdminPlaybackCommand))]
[JsonSerializable(typeof(AdminPlaybackCommandReceipt))]
[JsonSerializable(typeof(AdminPlaybackTerminate))]
[JsonSerializable(typeof(AdminPlaybackTerminateReceipt))]
[JsonSerializable(typeof(AdminIpUserCollection))]
[JsonSerializable(typeof(AdminTaskCollection))]
[JsonSerializable(typeof(AdminScanRun))]
[JsonSerializable(typeof(List<AdminScanRun>))]
[JsonSerializable(typeof(AdminDownloadPreparationList))]
[JsonSerializable(typeof(AdminDownloadPreparationReading))]
[JsonSerializable(typeof(AdminUser))]
[JsonSerializable(typeof(AdminUserCapabilities))]
[JsonSerializable(typeof(AdminAccessGroupCollection))]
[JsonSerializable(typeof(AdminUserDraft))]
[JsonSerializable(typeof(AdminUserCreated))]
[JsonSerializable(typeof(JsonObject))]
[JsonSerializable(typeof(AdminPasswordResetRequest))]
[JsonSerializable(typeof(AdminPasswordReset))]
[JsonSerializable(typeof(AdminSessionsRevoked))]
[JsonSerializable(typeof(AdminInvitationCapabilities))]
[JsonSerializable(typeof(AdminInvitationCollection))]
[JsonSerializable(typeof(AdminInvitationDraft))]
[JsonSerializable(typeof(AdminInvitationResend))]
[JsonSerializable(typeof(InvitationDelivery))]
[JsonSerializable(typeof(AdminPolicyDefaults))]
[JsonSerializable(typeof(AdminInviteCode))]
[JsonSerializable(typeof(AdminInviteCodeCollection))]
[JsonSerializable(typeof(AdminInviteCodeDraft))]
[JsonSerializable(typeof(AdminInviteCodeTopUp))]
[JsonSerializable(typeof(AdminInviteCodeChange))]
internal sealed partial class AdminJsonContext : JsonSerializerContext;
