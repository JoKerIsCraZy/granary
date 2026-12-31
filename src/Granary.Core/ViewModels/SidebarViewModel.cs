using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Profiles;
using Granary.Core.Auth;
using Granary.Core.Downloads;
using Granary.Core.Playback;
using Granary.Core.Servers;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels;

/// <summary>One library entry in the sidebar.</summary>
public sealed record SidebarLibrary(string Id, string Name, string Type);

/// <summary>
/// The sidebar shown once a profile is acting: the server's name and libraries on top and the profile at
/// the bottom, as in Silo's web client. It follows the session; a new server or profile reloads it. What could not be
/// read is asked for again after <see cref="RetryAfter"/>, and the rest once it is <see cref="StaleAfter"/> old, so a
/// library the profile hid elsewhere goes; the shown list stays while it is read again.
/// </summary>
public sealed partial class SidebarViewModel : ObservableObject, IDisposable
{
    /// <summary>A read that failed (the libraries, the profile, or its hidden libraries) is tried again after this.</summary>
    public static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(30);

    /// <summary>As the web's staleTime for the library list and its preferences.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(5);

    /// <summary>What the profile menu says when Sign out failed.</summary>
    public static string SignOutFailed => AppText.Get("granary.shell.signOutFailed");

    /// <summary>The profile's entry while a sign-out runs, as the web's own sign-out button says it.</summary>
    public static string SigningOutText => AppText.Get("web.settings.sessions.confirm.signingOut");

    // How long Switch Profile and Logout wait for an audio delay changed a moment before to be saved.
    private static readonly TimeSpan AudioDelayWait = TimeSpan.FromSeconds(2);

    private readonly ISessionManager _session;
    private readonly IServerRegistry _servers;
    private readonly ProfilesApi _profiles;
    private readonly VisibleLibraries _libraries;
    private readonly INavigationService _navigation;
    private readonly IUiDispatcher _dispatcher;
    private readonly TimeProvider _time;
    private readonly ILogger<SidebarViewModel> _logger;
    private readonly AudioDelay? _audioDelay;
    private readonly DownloadSignOut? _downloads;
    private (string? ServerId, string? ProfileId)? _loaded;
    private (string? ServerId, string? ProfileId)? _shown;
    private string? _accountShown;
    private int _generation;
    private ITimer? _readAgain;

    public SidebarViewModel(
        ISessionManager session,
        IServerRegistry servers,
        ProfilesApi profiles,
        VisibleLibraries libraries,
        INavigationService navigation,
        IUiDispatcher dispatcher,
        TimeProvider time,
        ILogger<SidebarViewModel> logger,
        AudioDelay? audioDelay = null,
        DownloadSignOut? downloads = null)
    {
        _session = session;
        _servers = servers;
        _profiles = profiles;
        _libraries = libraries;
        _navigation = navigation;
        _dispatcher = dispatcher;
        _time = time;
        _logger = logger;
        _audioDelay = audioDelay;
        _downloads = downloads;
        _session.Changed += OnSessionChanged;
        _servers.Changed += OnServersChanged;
        ShowOtherServers();
    }

    [ObservableProperty]
    public partial string ServerName { get; private set; } = "";

    /// <summary>
    /// "Couldn't sign out. Try again." once Sign out failed; empty otherwise, and again at the next Sign out or once another
    /// server or profile shows.
    /// </summary>
    [ObservableProperty]
    public partial string SignOutError { get; private set; } = "";

    /// <summary>The acting profile; null until it is loaded, or when the list could not be read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ProfileName), nameof(ProfileInitials), nameof(ProfileInitial), nameof(Avatar), nameof(AccountName))]
    public partial ProfileItemViewModel? Profile { get; private set; }

    /// <summary>The profile's name, or the account's while the profile is unknown.</summary>
    public string ProfileName => Profile?.Name ?? _session.Account?.Username ?? "";

    public string ProfileInitials => Profile?.Initials ?? ProfileItemViewModel.InitialsOf(ProfileName);

    /// <summary>
    /// The letter the profile's entry and menu show without a picture, as the web's sidebar avatar: the first of the
    /// profile's name, else of the account's, upper-case, else "?".
    /// </summary>
    public string ProfileInitial => string.IsNullOrEmpty(ProfileName) ? "?" : StringInfo.GetNextTextElement(ProfileName).ToUpperInvariant();

    /// <summary>
    /// The profile's picture (<c>avatar_url</c>); null without one, and at once while another profile or none acts. Read again
    /// with the profile, so a picture changed elsewhere shows within <see cref="StaleAfter"/>.
    /// </summary>
    public AvatarImage? Avatar => Profile?.Avatar;

    /// <summary>The account's name under the profile's in the profile menu, as the web's; empty when it is the same name.</summary>
    public string AccountName => Profile is { } profile && _session.Account?.Username is { Length: > 0 } username && username != profile.Name
        ? username
        : "";

    /// <summary>The libraries the profile browses: its hidden ones left out, in its order or else the server's.</summary>
    public ObservableCollection<SidebarLibrary> Libraries { get; } = [];

    /// <summary>The libraries were read for this server and profile: an empty list then means it browses none.</summary>
    [ObservableProperty]
    public partial bool AreLibrariesLoaded { get; private set; }

    /// <summary>The account administers the server: the sidebar offers Admin above Settings, as the web's menu does.</summary>
    [ObservableProperty]
    public partial bool IsAdmin { get; private set; }

    /// <summary>More than one server is saved: the profile menu offers Change server, which one server alone has no use for.</summary>
    [ObservableProperty]
    public partial bool HasOtherServers { get; private set; }

    /// <summary>Loads what the current session shows; does nothing when that is already shown.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        IsAdmin = _session is { State: SessionState.Ready, Account.IsAdmin: true };
        // The registry does not announce the list it reads at the start; the session restored from it does.
        ShowOtherServers();
        if (_session.Account?.Username != _accountShown)
        {
            // The account renamed elsewhere, its server and profile the same (SessionManager.RefreshAccountAsync): its name
            // stands in for a profile not loaded, and shows in the menu.
            _accountShown = _session.Account?.Username;
            AnnounceNames();
        }
        var key = (_session.ActiveServer?.Id, _session.ProfileId);
        if (_loaded == key)
        {
            return;
        }
        _loaded = key;
        int generation = ++_generation;
        ServerName = _session.ActiveServer?.Name ?? "";
        if (_shown != key)
        {
            // Another server or profile: nothing of the last one stays while this one's is read.
            _shown = key;
            SignOutError = "";
            Profile = null;
            Libraries.Clear();
            AreLibrariesLoaded = false;
            AnnounceNames();
        }
        if (_session is not { State: SessionState.Ready, ActiveServer: { } server, ProfileId: { } profileId })
        {
            return;
        }
        bool complete = false;
        try
        {
            var profileLoaded = LoadProfileAsync(server.BaseUri, profileId, generation, cancellationToken);
            var librariesLoaded = LoadLibrariesAsync(server.BaseUri, generation, cancellationToken);
            complete = (await Task.WhenAll(profileLoaded, librariesLoaded)).All(loaded => loaded);
        }
        finally
        {
            // A refresh a newer one overtook (another profile, say) leaves the outcome to that one.
            if (generation == _generation)
            {
                if (!complete)
                {
                    // The next refresh tries again.
                    _loaded = null;
                }
                ReadAgainIn(complete ? StaleAfter : RetryAfter);
            }
        }
    }

    // The names that read the account while the profile is unknown, and the menu's account line.
    private void AnnounceNames()
    {
        OnPropertyChanged(nameof(ProfileName));
        OnPropertyChanged(nameof(ProfileInitials));
        OnPropertyChanged(nameof(ProfileInitial));
        OnPropertyChanged(nameof(AccountName));
    }

    private async Task<bool> LoadProfileAsync(Uri server, string profileId, int generation, CancellationToken cancellationToken)
    {
        try
        {
            var collection = await _profiles.ListAsync(server, cancellationToken);
            if (generation == _generation && collection.Items.FirstOrDefault(p => p.Id == profileId) is { } profile)
            {
                Profile = ProfileItemViewModel.From(profile, server);
            }
            return true;
        }
        catch (Exception ex) when (IsFailedRead(ex, cancellationToken))
        {
            // The account name stands in.
            _logger.LogWarning("Could not load the acting profile for the sidebar ({Failure})", ApiFailureText.Describe(ex));
            return false;
        }
    }

    private async Task<bool> LoadLibrariesAsync(Uri server, int generation, CancellationToken cancellationToken)
    {
        try
        {
            var libraries = await _libraries.ListAsync(server, cancellationToken);
            if (generation == _generation)
            {
                // Read again in place: the entries change only where the list did.
                var shown = libraries.Items.Select(library => new SidebarLibrary(library.Id, library.Name, library.Type)).ToList();
                if (!shown.SequenceEqual(Libraries))
                {
                    Libraries.Clear();
                    shown.ForEach(Libraries.Add);
                }
                AreLibrariesLoaded = true;
            }
            // Without the profile's hidden libraries every one shows for now; they are asked for again.
            return libraries.PreferencesRead;
        }
        catch (Exception ex) when (IsFailedRead(ex, cancellationToken))
        {
            _logger.LogWarning("Could not load the libraries for the sidebar ({Failure})", ApiFailureText.Describe(ex));
            return false;
        }
    }

    // A refusal, no connection, or a timeout: the caller's own cancelling is not a failure to try again.
    private static bool IsFailedRead(Exception ex, CancellationToken cancellationToken) =>
        ex is HttpRequestException or SiloApiException || ex is OperationCanceledException && !cancellationToken.IsCancellationRequested;

    private void ReadAgainIn(TimeSpan delay)
    {
        _readAgain?.Dispose();
        _readAgain = _time.CreateTimer(_ => _dispatcher.Post(ReadAgain), null, delay, Timeout.InfiniteTimeSpan);
    }

    /// <summary>
    /// Reads the profile and the libraries again now, as after a profile was changed, added or deleted in Settings →
    /// Profiles: the server and profile are the same, so the session says nothing.
    /// </summary>
    public void ReadAgain()
    {
        _loaded = null;
        _ = RefreshSafelyAsync();
    }

    [RelayCommand]
    private async Task SwitchProfileAsync()
    {
        await SaveAudioDelayAsync();
        await _session.ClearProfileAsync();
    }

    /// <summary>
    /// What a screen reader says for the profile menu: "Elena menu", "Signing out…" while a sign-out runs, or the menu
    /// with why the last sign-out failed.
    /// </summary>
    public static string ProfileMenuName(string profileName, bool signingOut, string signOutError)
    {
        if (signingOut)
        {
            return SigningOutText;
        }
        string menu = AppText.Get("web.shell.sidebar.profileMenu", ("name", profileName));
        return string.IsNullOrEmpty(signOutError) ? menu : AppText.Get("granary.shell.profileMenuFailed", ("menu", menu), ("error", signOutError));
    }

    /// <summary>The profile's entry: its name, or "Signing out…" while a sign-out runs.</summary>
    public static string ProfileLabel(string profileName, bool signingOut) => signingOut ? SigningOutText : profileName;

    /// <summary>
    /// Signs out of the active server; when its account has downloads on this PC, after asking, and they go first. Whatever
    /// fails on the way (the question, this PC's sign-in data, the downloads) shows as <see cref="SignOutError"/>, never as the
    /// error's own text.
    /// </summary>
    [RelayCommand]
    private async Task SignOutAsync()
    {
        SignOutError = "";
        try
        {
            await SaveAudioDelayAsync();
            if (_downloads is not null && _session.ActiveServer is { } server)
            {
                await _downloads.SignOutAsync(server, CancellationToken.None);
                return;
            }
            await _session.SignOutAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Signing out failed: {Failure}", ApiFailureText.Describe(ex));
            SignOutError = SignOutFailed;
        }
    }

    // An audio delay changed a moment ago is this profile's, and could not be saved as it once another acts: it goes out
    // first, waited for a moment at most.
    private async Task SaveAudioDelayAsync()
    {
        if (_audioDelay?.SaveNowAsync() is { IsCompleted: false } save)
        {
            await Task.WhenAny(save, Task.Delay(AudioDelayWait, _time));
        }
    }

    /// <summary>The servers live in Settings → Servers, as the apps keep them under their settings.</summary>
    [RelayCommand]
    private void OpenServers() => _navigation.NavigateTo(AppRoute.Settings, "servers");

    public void Dispose()
    {
        _session.Changed -= OnSessionChanged;
        _servers.Changed -= OnServersChanged;
        _readAgain?.Dispose();
    }

    private void OnSessionChanged(object? sender, EventArgs e) => _dispatcher.Post(() => _ = RefreshSafelyAsync());

    private void OnServersChanged(object? sender, EventArgs e) => _dispatcher.Post(ShowOtherServers);

    private void ShowOtherServers() => HasOtherServers = _servers.Servers.Count > 1;

    private async Task RefreshSafelyAsync()
    {
        try
        {
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError("Could not refresh the sidebar ({Failure})", ApiFailureText.Describe(ex));
        }
    }
}
