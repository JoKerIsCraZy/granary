using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Catalog;
using Granary.Core.Auth;
using Granary.Core.Playback;
using Granary.Core.Servers;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels;

/// <summary>
/// Shuffle on a library, collection, series or season. The page supplies the scope once it knows there is a choice.
/// The server decides whether the profile may shuffle it, and which title plays first.
/// </summary>
public sealed partial class ShuffleAction(ISessionManager session, LibraryPageApi? api, INavigationService navigation,
    ILogger logger, Action<string> showMessage, KeptLibraryAnswers? kept = null) : ObservableObject
{
    private LibraryShuffleScope? _scope;
    private (string Entry, Uri Server, string Profile)? _owner;
    private LibraryShuffleCapability? _capability;
    private int _load;

    public static string NothingPlayable => AppText.Get("shuffle.nothingToPlay");

    public static string StartFailed => AppText.Get("web.shuffle.startFailed");

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand))]
    public partial bool IsAvailable { get; private set; }

    /// <summary>On a library's Collections tab, the button belongs beside the open collection's title.</summary>
    [ObservableProperty]
    public partial bool IsCollection { get; private set; }

    // Only a successful answer is kept, for this page's server and profile.
    internal async Task LoadAsync(ServerEntry? server, string? profileId, CancellationToken cancellationToken)
    {
        if (api is null || server is null || string.IsNullOrWhiteSpace(profileId) || !IsCurrent(server.Id, server.BaseUri, profileId))
        {
            return;
        }
        var owner = (server.Id, server.BaseUri, profileId);
        if (_owner != owner)
        {
            _owner = owner;
            _capability = null;
        }
        int load = ++_load;
        if (_capability is null)
        {
            try
            {
                var answer = kept is null
                    ? await api.GetShuffleCapabilityAsync(server.BaseUri, profileId, cancellationToken)
                    : await kept.AskAsync(server.BaseUri, "shuffle " + profileId, stop => api.GetShuffleCapabilityAsync(server.BaseUri, profileId, stop), cancellationToken);
                if (load != _load || cancellationToken.IsCancellationRequested || !IsCurrent(server.Id, server.BaseUri, profileId))
                {
                    return;
                }
                _capability = answer;
            }
            catch (Exception ex) when (LibraryErrors.IsExpected(ex) || ex is ProfileChangedException)
            {
                if (!cancellationToken.IsCancellationRequested && ex is not ProfileChangedException)
                {
                    logger.LogInformation("Shuffle unavailable ({Failure})", ApiFailureText.Describe(ex));
                }
                return;
            }
        }
        Show();
    }

    internal void Reset()
    {
        _load++;
        SetScope(null);
    }

    internal void SetScope(LibraryShuffleScope? scope)
    {
        if (_scope != scope)
        {
            StartCommand.Cancel();
            _scope = scope;
            IsCollection = scope?.Kind is CatalogSources.LibraryCollection or CatalogSources.UserCollection;
        }
        Show();
    }

    private void Show() => IsAvailable = _scope is { } scope && !string.IsNullOrWhiteSpace(scope.Id)
        && _capability?.CanShuffle(scope.Kind) == true && _owner is { } owner && IsCurrent(owner.Entry, owner.Server, owner.Profile);

    private bool IsCurrent(string entry, Uri server, string profile) =>
        session is { State: SessionState.Ready, ActiveServer: { } active } && active.Id == entry && active.BaseUri == server && session.ProfileId == profile;

    [RelayCommand(CanExecute = nameof(IsAvailable))]
    private async Task StartAsync(CancellationToken cancellationToken)
    {
        if (api is null || !IsAvailable || _scope is not { } scope || _owner is not { } owner || !IsCurrent(owner.Entry, owner.Server, owner.Profile))
        {
            return;
        }
        // The player is an overlay: a Play pressed while the server picks does not navigate away from this page.
        long starts = navigation.PlayerStarts;
        showMessage("");
        try
        {
            var shuffle = await api.StartShuffleAsync(owner.Server, owner.Profile, scope, cancellationToken);
            if (cancellationToken.IsCancellationRequested || starts != navigation.PlayerStarts || !IsCurrent(owner.Entry, owner.Server, owner.Profile))
            {
                return;
            }
            if (!shuffle.IsPlayable)
            {
                showMessage(NothingPlayable);
                return;
            }
            navigation.NavigateTo(AppRoute.Player, PlayRequest.Shuffled(shuffle, owner.Entry, owner.Profile));
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex) || ex is ProfileChangedException)
        {
            if (cancellationToken.IsCancellationRequested || starts != navigation.PlayerStarts || ex is ProfileChangedException
                || !IsCurrent(owner.Entry, owner.Server, owner.Profile))
            {
                return;
            }
            logger.LogWarning("Shuffle could not start ({Failure})", ApiFailureText.Describe(ex));
            showMessage(ex is SiloApiException { Status: 409 } ? NothingPlayable : StartFailed);
        }
    }
}
