namespace Granary.Core.Api;

/// <summary>Problem codes the client branches on (silo-server/internal/apiv2/problem.go).</summary>
public static class ProblemCodes
{
    public const string Unknown = "unknown";
    public const string AuthenticationRequired = "authentication_required";
    public const string InvalidToken = "invalid_token";
    public const string SessionExpired = "session_expired";
    public const string TokenRefreshRequired = "token_refresh_required";
    public const string PermissionDenied = "permission_denied";
    public const string ProfileVerificationRequired = "profile_verification_required";
    public const string PasswordChangeRequired = "password_change_required";
    public const string LocalLoginDisabled = "local_login_disabled";
    public const string NotFound = "not_found";
    public const string Conflict = "conflict";
    public const string ValidationFailed = "validation_failed";
    public const string MalformedRequest = "malformed_request";
    public const string InvalidCursor = "invalid_cursor";
    public const string RateLimited = "rate_limited";
    public const string DependencyUnavailable = "dependency_unavailable";
    public const string CapabilityNotConfigured = "capability_not_configured";

    /// <summary>409: an administrator turned the feature off, such as issue reporting; hide it.</summary>
    public const string CapabilityDisabled = "capability_disabled";

    /// <summary>409 on a playback mutation: the <c>installation_id</c> is not this server's. Refetch capabilities, start a new attempt.</summary>
    public const string InstallationChanged = "installation_changed";

    /// <summary>
    /// 410 on progress or replan: an administrator ended the session, or the server ended it for staying paused too long
    /// and the start did not list <c>paused_timeout_v1</c>. Leave playback; do not restart. A control ticket and media get it
    /// for other ends too.
    /// </summary>
    public const string PlaybackSessionEnded = "playback_session_ended";

    /// <summary>
    /// 410 on progress, replan or the control ticket: the server ended the session because it stayed paused longer than the
    /// administrator allows (<c>paused_timeout_v1</c>, protocol v3 6.3). Leave playback with its own notice; do not restart.
    /// </summary>
    public const string PlaybackSessionPausedTimeout = "playback_session_paused_timeout";

    /// <summary>409 on progress: the same sequence was sent with a different sample (a client bug).</summary>
    public const string ProgressConflict = "progress_conflict";

    /// <summary>409 on start: the <c>playback_attempt_id</c> was used before with a different body.</summary>
    public const string IdempotencyConflict = "idempotency_conflict";
    public const string DeviceLoginExpired = "device_login_expired";
    public const string ClientUpgradeRequired = "client_upgrade_required";

    /// <summary>409 on a download's file: the server cleaned up its prepared copy. Ask <c>/prepare</c> once, then wait for <c>ready</c>.</summary>
    public const string PreparedFileExpired = "prepared_file_expired";

    /// <summary>501: the server cannot deliver what was asked, such as a download quality it cannot prepare.</summary>
    public const string CapabilityUnsupported = "capability_unsupported";
}
