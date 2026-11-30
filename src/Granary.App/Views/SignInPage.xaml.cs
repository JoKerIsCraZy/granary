using System.ComponentModel;
using Granary.App.Controls;
using Granary.Core.Servers;
using Granary.Core.Texts;
using Granary.Core.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.UI.Xaml.Navigation;
using Windows.System;

namespace Granary.App.Views;

/// <summary>Password form above device (QR) sign-in for one saved server; the parameter is its entry id.</summary>
public sealed partial class SignInPage : Page, IOwnFocus
{
    private bool _deviceSignInStarted;
    private bool _formFocused;

    // Set once the server said how it signs in: what takes the first focus, and whether the code starts at once, wait for it.
    private bool _optionsLoaded;

    // The server's pictures loading or shown now; a failure of any other is stale.
    private BitmapImage? _serverMark;
    private BitmapImage? _loginBackground;

    public SignInPage()
    {
        ViewModel = App.Services.GetRequiredService<SignInViewModel>();
        InitializeComponent();
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    public SignInViewModel ViewModel { get; }

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        _optionsLoaded = false;
        await ViewModel.LoadAsync(e.Parameter as string);
        _optionsLoaded = true;
        StartWhenAllowed();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        // A provider sign-in open in the browser is not waited for once the screen is left.
        ViewModel.CancelBrowserSignIn();
        _deviceSignInStarted = false;
        _formFocused = false;
        _optionsLoaded = false;
        DeviceSignIn.SizeChanged -= OnDeviceSignInSizeChanged;
        DeviceSignIn.Stop();
        DeviceSignIn.Visibility = Visibility.Collapsed;
        ShowCodeButton.Visibility = Visibility.Visible;
        base.OnNavigatedFrom(e);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SignInViewModel.CanUseCredentials) or nameof(SignInViewModel.IsPasswordSignInAvailable)
            or nameof(SignInViewModel.HasProviders))
        {
            StartWhenAllowed();
        }
        else if (e.PropertyName == nameof(SignInViewModel.ServerMark))
        {
            ShowServerMark();
        }
        else if (e.PropertyName == nameof(SignInViewModel.LoginBackground))
        {
            ShowLoginBackground(ViewModel.LoginBackground);
        }
        else if (e.PropertyName == nameof(SignInViewModel.Status))
        {
            // The refusal's box appears with it, too late for a live region.
            Announcer.Announce(this, ViewModel.Status, "SignInStatus");
        }
    }

    // The server's mark in place of Silo's while it opens; Silo's stays where the server has none or its picture fails.
    private void ShowServerMark()
    {
        if (ViewModel.ServerMark is not { } url)
        {
            ShowSiloMark();
            return;
        }
        if (_serverMark?.UriSource == url)
        {
            return;
        }
        var image = new BitmapImage { DecodePixelType = DecodePixelType.Logical, DecodePixelHeight = 44 };
        image.ImageFailed += OnServerMarkFailed;
        image.UriSource = url;
        _serverMark = image;
        ServerMarkImage.Source = image;
        ServerMarkImage.Visibility = Visibility.Visible;
        SiloMark.Visibility = Visibility.Collapsed;
    }

    // Only the picture that shows now: one replaced meanwhile fails unseen.
    private void OnServerMarkFailed(object sender, ExceptionRoutedEventArgs e)
    {
        if (ReferenceEquals(sender, _serverMark))
        {
            ShowSiloMark();
        }
    }

    private void ShowSiloMark()
    {
        _serverMark = null;
        ServerMarkImage.Source = null;
        ServerMarkImage.Visibility = Visibility.Collapsed;
        SiloMark.Visibility = Visibility.Visible;
    }

    // The shell's own background gives way to the picture, which shows under the web's scrim; without one it is as before.
    // Decoded at most as wide as the server stores it (silo-server internal/branding/assets.go), whatever it sends.
    private void ShowLoginBackground(Uri? url)
    {
        if (url is null)
        {
            _loginBackground = null;
            LoginBackgroundImage.Source = null;
            LoginBackgroundImage.Visibility = Visibility.Collapsed;
            LoginScrim.Visibility = Visibility.Collapsed;
            Shell.ClearValue(BackgroundProperty);
            return;
        }
        if (_loginBackground?.UriSource == url)
        {
            return;
        }
        var image = new BitmapImage { DecodePixelType = DecodePixelType.Logical, DecodePixelWidth = MaxLoginBackgroundWidth };
        image.ImageFailed += OnLoginBackgroundFailed;
        image.UriSource = url;
        _loginBackground = image;
        LoginBackgroundImage.Source = image;
        LoginBackgroundImage.Visibility = Visibility.Visible;
        LoginScrim.Visibility = Visibility.Visible;
        Shell.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent);
    }

    private void OnLoginBackgroundFailed(object sender, ExceptionRoutedEventArgs e)
    {
        if (ReferenceEquals(sender, _loginBackground))
        {
            ShowLoginBackground(null);
        }
    }

    private const int MaxLoginBackgroundWidth = 2560;

    // Every way waits for the consent to an unencrypted connection. As on Silo's web, the code shows when asked for
    // ("Show QR code"); a server with neither password sign-in nor a provider has only the code, so it shows at once.
    private void StartWhenAllowed()
    {
        if (!_optionsLoaded || !ViewModel.CanUseCredentials)
        {
            return;
        }
        if (!ViewModel.IsPasswordSignInAvailable)
        {
            if (!ViewModel.HasProviders)
            {
                StartDeviceSignIn();
            }
            else if (!_formFocused)
            {
                // No form: the first provider takes the focus the username box would, once the list has made its buttons.
                _formFocused = true;
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (ProvidersList.ContainerFromIndex(0) is DependencyObject container
                        && Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(container) > 0
                        && Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(container, 0) is Control first)
                    {
                        first.Focus(FocusState.Programmatic);
                    }
                });
            }
        }
        else if (!_formFocused)
        {
            // Queued: the form's bindings show it after this handler, and a collapsed box takes no focus.
            _formFocused = true;
            DispatcherQueue.TryEnqueue(() => UsernameBox.Focus(FocusState.Programmatic));
        }
    }

    // The button goes away, so its focus moves on to the code: keyboard and screen reader users stay in place.
    private void OnShowCodeClick(object sender, RoutedEventArgs e)
    {
        var focus = ShowCodeButton.FocusState;
        StartDeviceSignIn();
        DispatcherQueue.TryEnqueue(() => DeviceSignIn.Focus(focus == FocusState.Unfocused ? FocusState.Programmatic : focus));
    }

    // Device sign-in also brings tokens over the connection, so it needs the same consent. Once per visit: a second
    // start would replace the first run, cancelling its request in flight.
    private void StartDeviceSignIn()
    {
        if (!_deviceSignInStarted && ViewModel.CanUseCredentials && ViewModel.Server is { } server)
        {
            _deviceSignInStarted = true;
            ShowCodeButton.Visibility = Visibility.Collapsed;
            DeviceSignIn.Visibility = Visibility.Visible;
            DeviceSignIn.SizeChanged += OnDeviceSignInSizeChanged;
            DeviceSignIn.Start(server);
        }
    }

    // The code opens below the form, mostly past the window's edge: scroll to it as it grows into place, until its
    // texts have come (they arrive a moment after the frame) or the run has ended without a code. Later changes must
    // not move a page being typed in.
    private void OnDeviceSignInSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (DeviceSignIn.ViewModel.HasCode || !DeviceSignIn.ViewModel.IsActive)
        {
            DeviceSignIn.SizeChanged -= OnDeviceSignInSizeChanged;
        }
        DeviceSignIn.StartBringIntoView();
    }

    private void OnProviderClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ProviderButtonViewModel button })
        {
            ViewModel.SignInWithProviderCommand.Execute(button);
        }
    }

    private void OnPasswordKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && ViewModel.SignInCommand.CanExecute(null))
        {
            ViewModel.SignInCommand.Execute(null);
            e.Handled = true;
        }
    }

    // Instance methods because x:Bind function bindings call them on the page.
    public string Heading(string serverName) =>
        string.IsNullOrEmpty(serverName) ? AppText.Get("web.auth.signIn") : AppText.Get("web.auth.login.heading", ("server", serverName));

    // The web shows the server's name as the card's title; screen readers hear Heading.
    public string Title(string serverName) => string.IsNullOrEmpty(serverName) ? AppText.Get("web.auth.signIn") : serverName;

    public string SignInLabel(bool isRunning) => isRunning ? AppText.Get("web.auth.login.signingIn") : AppText.Get("web.auth.signIn");

    // Without password sign-in or a provider the code is the only way, so the heading does not offer it "instead".
    public string DeviceHeading(bool isPasswordSignInAvailable, bool hasProviders) =>
        HasOtherWay(isPasswordSignInAvailable, hasProviders) == Visibility.Visible
            ? AppText.Get("web.auth.login.device.title")
            : AppText.Get("granary.signIn.deviceOnly");

    public Visibility HasOtherWay(bool isPasswordSignInAvailable, bool hasProviders) =>
        isPasswordSignInAvailable || hasProviders ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ShowsProviders(bool canUseCredentials, bool hasProviders) =>
        canUseCredentials && hasProviders ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ShowsPasswordForm(bool canUseCredentials, bool isPasswordSignInAvailable) =>
        canUseCredentials && isPasswordSignInAvailable ? Visibility.Visible : Visibility.Collapsed;

    public Visibility HasText(string text) => string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;

    public Visibility NeedsConsent(bool isUnencrypted, bool accepted) => isUnencrypted && !accepted ? Visibility.Visible : Visibility.Collapsed;
}
