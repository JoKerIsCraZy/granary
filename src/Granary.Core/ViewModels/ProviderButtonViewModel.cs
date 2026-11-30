using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api.Auth;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels;

public enum ProviderButtonState
{
    Ready,

    /// <summary>The provider's sign-in is open in the browser.</summary>
    Waiting,

    /// <summary>The browser came back; the sign-in is being finished.</summary>
    Finishing,
}

/// <summary>
/// One provider's button on the sign-in screen: the web's "Sign in with …" (<c>signIn.withProvider</c> on
/// <c>pages/Login.tsx</c>), and the apps' "Waiting for sign-in…" while its browser sign-in runs.
/// </summary>
public sealed partial class ProviderButtonViewModel(AuthProvider provider) : ObservableObject
{
    public AuthProvider Provider { get; } = provider;

    /// <summary>The provider's name as the administrator set it.</summary>
    public string Name => Provider.DisplayName;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Label))]
    public partial ProviderButtonState State { get; set; }

    public string Label => State switch
    {
        ProviderButtonState.Waiting => AppText.Get("granary.signIn.provider.waiting"),
        ProviderButtonState.Finishing => AppText.Get("web.auth.login.signingIn"),
        _ => AppText.Get("signIn.withProvider", ("provider", Name)),
    };
}
