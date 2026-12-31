namespace Granary.Core.ViewModels.Admin;

/// <summary>The pages of the admin area, as <c>AppRoute.Admin</c>'s parameter names them.</summary>
public static class AdminPages
{
    public const string Dashboard = "dashboard";

    public const string Tasks = "tasks";

    /// <summary>The playback sessions running now.</summary>
    public const string Activity = "activity";

    public const string Diagnostics = "diagnostics";

    public const string Insights = "insights";

    public const string Logs = "logs";

    /// <summary>The media request queue and its decisions.</summary>
    public const string Requests = "requests";

    public const string Libraries = "libraries";

    /// <summary>Problems reported by viewers.</summary>
    public const string Issues = "issues";

    /// <summary>The accounts, their invitations and invite codes.</summary>
    public const string Users = "users";

    public const string Devices = "devices";

    /// <summary>Users on its Invitations tab, as the web's <c>/admin/users?tab=invitations</c>.</summary>
    public const string Invitations = "invitations";

    public const string Downloads = "downloads";

    /// <summary>Users on its Invite Codes tab, as the web's <c>/admin/users?tab=invite-codes</c>.</summary>
    public const string InviteCodes = "invite-codes";
}
