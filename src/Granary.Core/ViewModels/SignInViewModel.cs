using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Auth;
using Granary.Core.Api.Theme;
using Granary.Core.Auth;
using Granary.Core.Auth.External;
using Granary.Core.Servers;
using Granary.Core.Texts;
using Granary.Core.Theme;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels;

/// <summary>
/// Sign-in for one saved server: with a provider in the browser (docs/api-contract.md, 4.3) and with a password (4.1), as
/// the server offers them. Device sign-in runs beside it in its own view model. On success the session changes and the shell
/// moves on.
/// </summary>
public sealed partial class SignInViewModel(
    ISessionManager session,
    IServerRegistry registry,
    AuthApi auth,
    BrandingApi branding,
    ExternalSignInFlow browserSignIn,
    INavigationService navigation,
    ILogger<SignInViewModel> logger) : ObservableObject
{
    // The browser sign-in running now; Cancel ends it.
    private CancellationTokenSource? _browserRun;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SignInCommand))]
    [NotifyPropertyChangedFor(nameof(IsUnencrypted), nameof(CanUseCredentials), nameof(ServerName))]
    public partial ServerEntry? Server { get; private set; }

    /// <summary>
    /// The server's name, empty while none is known: what the page's title is bound to. x:Bind does not call a function for
    /// an argument that is null, so bound to <see cref="Server"/> the title stayed empty without one.
    /// </summary>
    public string ServerName => Server?.Name ?? "";

    /// <summary>
    /// A plain http:// server: passwords and tokens would travel readable by anyone on the network, so
    /// neither form works until the user agrees (docs/api-contract.md, 3.2).
    /// </summary>
    public bool IsUnencrypted => Server?.BaseUri.Scheme == Uri.UriSchemeHttp;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SignInCommand))]
    [NotifyPropertyChangedFor(nameof(CanUseCredentials))]
    public partial bool IsUnencryptedAccepted { get; private set; }

    /// <summary>True when sign-in may send credentials: the connection is encrypted, or the user accepted that it is not.</summary>
    public bool CanUseCredentials => Server is not null && (!IsUnencrypted || IsUnencryptedAccepted);

    /// <summary>One button per provider the server lets an app sign in with in the browser, the default one first.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProviders))]
    public partial IReadOnlyList<ProviderButtonViewModel> Providers { get; private set; } = [];

    public bool HasProviders => Providers.Count > 0;

    /// <summary>A provider sign-in is open in the browser or finishing.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanCancelBrowserSignIn))]
    [NotifyCanExecuteChangedFor(nameof(CancelBrowserSignInCommand), nameof(SignInCommand))]
    public partial bool IsBrowserSignInRunning { get; private set; }

    /// <summary>The browser came back and the sign-in is being finished; it can no longer be cancelled.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanCancelBrowserSignIn))]
    [NotifyCanExecuteChangedFor(nameof(CancelBrowserSignInCommand))]
    public partial bool IsFinishingBrowserSignIn { get; private set; }

    public bool CanCancelBrowserSignIn => IsBrowserSignInRunning && !IsFinishingBrowserSignIn;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SignInCommand))]
    public partial string Username { get; set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SignInCommand))]
    public partial string Password { get; set; } = "";

    /// <summary>False when the server only allows external sign-in; device sign-in still works then.</summary>
    [ObservableProperty]
    public partial bool IsPasswordSignInAvailable { get; private set; } = true;

    [ObservableProperty]
    public partial string Status { get; private set; } = "";

    /// <summary>
    /// The server's own mark beside its name, from its public branding; null shows Silo's mark, as the web's
    /// <c>components/SiloBrand.tsx</c> falls back to it. The mark last seen shows until the server answers.
    /// </summary>
    [ObservableProperty]
    public partial Uri? ServerMark { get; private set; }

    /// <summary>The server's login background (<c>login_bg_url</c>), behind the screen as on the web; null keeps Granary's own.</summary>
    [ObservableProperty]
    public partial Uri? LoginBackground { get; private set; }

    /// <summary>The line under the name: the administrator's login subtitle, else the web's default (<c>hooks/useServerBranding.ts</c>).</summary>
    [ObservableProperty]
    public partial string LoginSubtitle { get; private set; } = AppText.Get("web.auth.loginSubtitle.default");

    public async Task LoadAsync(string? serverEntryId, CancellationToken cancellationToken = default)
    {
        Server = (serverEntryId is null ? null : registry.Find(serverEntryId)) ?? session.ActiveServer;
        if (Server is null)
        {
            Status = AppText.Get("granary.signIn.serverGone");
            return;
        }
        ServerMark = ServerAssets.Saved(Server.BaseUri, Server.Branding?.Mark);
        // Not waited for: the form, the focus and the code start as soon as the server said how it signs in.
        BrandingRead = ReadBrandingAsync(Server, cancellationToken);
        try
        {
            var options = await SignInOptions.LoadAsync(auth, Server.BaseUri, cancellationToken);
            Providers = [.. options.BrowserProviders.Select(p => new ProviderButtonViewModel(p))];
            IsPasswordSignInAvailable = options.AcceptsPasswords;
        }
        catch (Exception ex) when (ex is HttpRequestException or SiloApiException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // Keep the form: the login answer says what is allowed. A read that timed out counts as one that failed.
            logger.LogWarning(ex, "Could not read the sign-in options of server {ServerEntryId}", Server.Id);
        }
    }

    /// <summary>The read of the server's branding that <see cref="LoadAsync"/> starts and does not wait for; a failed read keeps what shows.</summary>
    public Task BrandingRead { get; private set; } = Task.CompletedTask;

    // silo-server internal/branding DefaultLoginSubtitle: server text, so it stays English.
    private const string ServerDefaultLoginSubtitle = "Sign in with an existing account.";

    // The branding is public (docs/api-contract.md), so it is read before anyone signs in, as the web's login page reads it.
    // A read that fails keeps what shows: the mark last seen, and the default subtitle.
    private async Task ReadBrandingAsync(ServerEntry server, CancellationToken cancellationToken)
    {
        try
        {
            var answer = await branding.GetAsync(server.BaseUri, cancellationToken);
            ServerMark = ServerAssets.Resolve(server.BaseUri, answer.MarkUrl);
            LoginBackground = ServerAssets.Resolve(server.BaseUri, answer.LoginBgUrl);
            // The server sends its English default when no administrator set one; the web shows its translation then
            // (contexts/BrandingProvider.tsx, SERVER_DEFAULT_LOGIN_SUBTITLE).
            LoginSubtitle = string.IsNullOrWhiteSpace(answer.LoginSubtitle) || answer.LoginSubtitle == ServerDefaultLoginSubtitle
                ? AppText.Get("web.auth.loginSubtitle.default")
                : answer.LoginSubtitle;
        }
        catch (Exception ex) when (ex is HttpRequestException or SiloApiException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            logger.LogWarning(ex, "Could not read the branding of server {ServerEntryId}", server.Id);
        }
    }

    /// <summary>
    /// Signs in with <paramref name="button"/>'s provider in the browser, as Silo's apps do: the button says it waits, Cancel
    /// stops waiting, and once the browser came back the sign-in finishes like a password sign-in. Needs the same consent to
    /// an unencrypted connection as a password: the session's tokens come over it.
    /// </summary>
    [RelayCommand]
    private async Task SignInWithProviderAsync(ProviderButtonViewModel button)
    {
        ArgumentNullException.ThrowIfNull(button);
        // One sign-in at a time: a password sign-in under way would race this one to store its session.
        if (Server is not { } server || !CanUseCredentials || IsBrowserSignInRunning || SignInCommand.IsRunning)
        {
            return;
        }
        using var run = new CancellationTokenSource();
        _browserRun = run;
        Status = "";
        IsBrowserSignInRunning = true;
        button.State = ProviderButtonState.Waiting;
        try
        {
            var arrived = await browserSignIn.WaitForBrowserAsync(server, button.Provider, run.Token);
            // A Cancel that came while the redirect was being checked still counts: nothing is redeemed.
            run.Token.ThrowIfCancellationRequested();
            IsFinishingBrowserSignIn = true;
            button.State = ProviderButtonState.Finishing;
            // Not cancelled from here on: the server opens the session as the code is redeemed.
            await browserSignIn.CompleteAsync(arrived, CancellationToken.None);
        }
        catch (OperationCanceledException) when (run.IsCancellationRequested)
        {
            logger.LogInformation("Provider sign-in to server {ServerEntryId} was cancelled", server.Id);
        }
        catch (ExternalSignInException ex)
        {
            Status = ex.Message;
        }
        catch (SiloApiException ex)
        {
            logger.LogInformation("Provider sign-in to server {ServerEntryId} failed with {Status} {Code}", server.Id, ex.Status, ex.Code);
            Status = Describe(ex);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning("Provider sign-in to server {ServerEntryId} could not reach the server ({Failure})", server.Id, ex.HttpRequestError);
            Status = AppText.Get("granary.signIn.unreachable", ("name", server.Name));
        }
        catch (OperationCanceledException)
        {
            // Not Cancel: a request that timed out.
            logger.LogWarning("Provider sign-in to server {ServerEntryId} timed out", server.Id);
            Status = AppText.Get("granary.signIn.unreachable", ("name", server.Name));
        }
        finally
        {
            button.State = ProviderButtonState.Ready;
            _browserRun = null;
            IsFinishingBrowserSignIn = false;
            IsBrowserSignInRunning = false;
        }
    }

    /// <summary>Stops waiting for the browser; the page calls it too when it is left.</summary>
    [RelayCommand(CanExecute = nameof(CanCancelBrowserSignIn))]
    public void CancelBrowserSignIn()
    {
        if (!IsFinishingBrowserSignIn)
        {
            _browserRun?.Cancel();
        }
    }

    [RelayCommand(CanExecute = nameof(CanSignIn))]
    private async Task SignInAsync(CancellationToken cancellationToken)
    {
        Status = "";
        try
        {
            await session.SignInWithPasswordAsync(Server!, Username.Trim(), Password, cancellationToken);
        }
        catch (SiloApiException ex)
        {
            logger.LogInformation("Password sign-in to server {ServerEntryId} failed with {Status} {Code}", Server!.Id, ex.Status, ex.Code);
            Status = ex.Code == ProblemCodes.LocalLoginDisabled ? PasswordDisabled() : Describe(ex);
            if (ex.Code == ProblemCodes.LocalLoginDisabled)
            {
                IsPasswordSignInAvailable = false;
            }
        }
        catch (HttpRequestException ex) when (ex.HttpRequestError == HttpRequestError.InvalidResponse)
        {
            logger.LogWarning(ex, "Password sign-in to server {ServerEntryId} got an answer it cannot use", Server!.Id);
            Status = AppText.Get("granary.signIn.unexpectedAnswer", ("name", Server.Name));
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Password sign-in to server {ServerEntryId} could not reach the server", Server!.Id);
            Status = AppText.Get("granary.signIn.unreachable", ("name", Server.Name));
        }
        finally
        {
            Password = "";
        }
    }

    [RelayCommand]
    private void UseAnotherServer() => navigation.NavigateTo(AppRoute.Servers);

    [RelayCommand]
    private void AcceptUnencrypted()
    {
        logger.LogInformation("The user accepted unencrypted sign-in to server {ServerEntryId}", Server?.Id);
        IsUnencryptedAccepted = true;
    }

    // With providers on the screen, the web's words point at them by name; without, Granary's at the phone below.
    private string PasswordDisabled()
    {
        if (Providers.Count == 0)
        {
            return AppText.Get("granary.signIn.passwordDisabled");
        }
        string names = Providers.Select(p => p.Name)
            .Aggregate((first, next) => AppText.Get("web.auth.login.providerAlternatives", ("first", first), ("next", next)));
        return AppText.Get("web.auth.login.passwordDisabledUseProvider", ("providers", names));
    }

    // Not while a provider sign-in waits or finishes: both would store a session for this server.
    private bool CanSignIn() => !IsBrowserSignInRunning && CanUseCredentials && !string.IsNullOrWhiteSpace(Username) && Password.Length > 0;

    internal static string Describe(SiloApiException error) => error switch
    {
        // There is no dedicated code for bad credentials (docs/api-contract.md, 4.1).
        { Status: 401 } => AppText.Get("granary.signIn.wrongCredentials"),
        { Code: ProblemCodes.LocalLoginDisabled } => AppText.Get("granary.signIn.passwordDisabled"),
        // As the web's sign-in words permission_denied: before sign-in the only denial is a disabled account.
        { Code: ProblemCodes.PermissionDenied } => AppText.Get("web.auth.oauthFailure.accountDisabled"),
        { Status: 429 } => TooManyAttempts(error.RetryAfter),
        { Status: 503 } => AppText.Get("granary.signIn.busy"),
        // Directory (LDAP) outcomes come with a text meant for people.
        { Status: 403 or 409, Problem.Detail: { Length: > 0 } detail } => detail,
        _ => AppText.Get("granary.signIn.failed", ("status", error.Status)),
    };

    // A whole message for each wait: later, in a minute, or in so many minutes.
    private static string TooManyAttempts(TimeSpan? retryAfter) => retryAfter switch
    {
        null => AppText.Get("granary.signIn.tooManyAttempts.later"),
        { TotalSeconds: <= 60 } => AppText.Get("granary.signIn.tooManyAttempts.inAMinute"),
        { } wait => AppText.Get("granary.signIn.tooManyAttempts.minutes", ("count", ApiFailureText.WholeMinutes(wait))),
    };
}
