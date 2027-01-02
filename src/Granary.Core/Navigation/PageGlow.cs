using Granary.Core.Abstractions;

namespace Granary.Core.Navigation;

/// <summary>The web's main layout glow, at the same strength in Granary's Admin area too.</summary>
public static class PageGlow
{
    public static double Opacity(AppRoute? route, bool signedIn) => !signedIn ? 0 : route switch
    {
        null or AppRoute.Servers or AppRoute.AddServer or AppRoute.SignIn or AppRoute.ChangePassword or AppRoute.ProfilePicker => 0,
        AppRoute.Player or AppRoute.Reader or AppRoute.PluginApp => 0,
        // These pages paint their own background from edge to edge, even while their artwork loads.
        AppRoute.Item or AppRoute.Title or AppRoute.BoxSet => 0,
        _ => 0.08,
    };
}
