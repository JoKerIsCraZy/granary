using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Abstractions;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Profiles;
using Granary.Core.Auth;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Cards;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels;

/// <summary>
/// The Collections page, as Silo's web shows it (<c>pages/Collections.tsx</c>): one wall (<see cref="Wall"/>) of the
/// profile's own collections in its order, the ones other profiles on the login share with it (by owner, in the login's
/// profile order), and the server's (<see cref="ServerCollectionsViewModel"/>). A collection opens as a list of its titles
/// (<see cref="AppRoute.Collection"/>). Each list fails on its own: the others still show.
/// </summary>
public sealed partial class CollectionsViewModel : ObservableObject
{
    private readonly ISessionManager _session;
    private readonly CollectionsApi _collections;
    private readonly ProfilesApi _profiles;
    private readonly INavigationService _navigation;
    private readonly IConfirmation _confirmation;
    private readonly ILogger<CollectionsViewModel> _logger;
    // The profile's own collections, in its order, and the ones other profiles share with it.
    private readonly List<MediaCard> _own = [];
    private readonly List<MediaCard> _shared = [];
    // The ids of both: they open as personal collections.
    private readonly HashSet<string> _personal = new(StringComparer.Ordinal);
    private (string? ServerId, string? ProfileId)? _loadedFor;
    private CancellationTokenSource _run = new();

    public CollectionsViewModel(ISessionManager session, CollectionsApi collections, LibraryPageApi pages, ProfilesApi profiles,
        INavigationService navigation, IConfirmation confirmation, ILogger<CollectionsViewModel> logger)
    {
        _session = session;
        _collections = collections;
        _profiles = profiles;
        _navigation = navigation;
        _confirmation = confirmation;
        _logger = logger;
        Server = new ServerCollectionsViewModel(pages, navigation, logger);
        Server.CardsChanged += OnServerCardsChanged;
        Subtitle = AppText.Get("web.collections.page.subtitle");
    }

    public ServerCollectionsViewModel Server { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoading), nameof(HasError), nameof(IsReady))]
    public partial LibraryLoadState State { get; private set; }

    /// <summary>Why nothing could be shown.</summary>
    [ObservableProperty]
    public partial string ErrorMessage { get; private set; } = "";

    /// <summary>Why the profile's own and shared collections are missing while the server's show.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOwnError))]
    public partial string OwnErrorMessage { get; private set; } = "";

    /// <summary>Why the server's collections are missing while the profile's show.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasServerError))]
    public partial string ServerErrorMessage { get; private set; } = "";

    /// <summary>"Yours and the server's.", naming the shared ones too on a login with other profiles.</summary>
    [ObservableProperty]
    public partial string Subtitle { get; private set; } = "";

    public bool HasOwnError => OwnErrorMessage.Length > 0;

    public bool HasServerError => ServerErrorMessage.Length > 0;

    public bool IsLoading => State == LibraryLoadState.Loading;

    public bool HasError => State == LibraryLoadState.Error;

    public bool IsReady => State == LibraryLoadState.Ready;

    /// <summary>
    /// Loads the page from All, unless <paramref name="isReturn"/> (Back from a collection) finds it shown for the same profile.
    /// </summary>
    public Task ActivateAsync(bool isReturn)
    {
        bool current = _loadedFor == Key() && State is LibraryLoadState.Ready or LibraryLoadState.Loading;
        if (isReturn && current)
        {
            return Task.CompletedTask;
        }
        _show = ShowsAll;
        return LoadAsync();
    }

    [RelayCommand]
    private async Task LoadAsync()
    {
        var previous = _run;
        _run = new CancellationTokenSource();
        previous.Cancel();
        previous.Dispose();
        var token = _run.Token;
        _own.Clear();
        _shared.Clear();
        _personal.Clear();
        _ownCollections.Clear();
        Notice = "";
        Server.Clear();
        ClearWall();
        OwnErrorMessage = "";
        ServerErrorMessage = "";
        if (_session is not { State: SessionState.Ready, ActiveServer: { } server })
        {
            _loadedFor = null;
            State = LibraryLoadState.Idle;
            return;
        }
        _loadedFor = Key();
        State = LibraryLoadState.Loading;
        ShowSkeletons();
        var personal = _collections.ListAsync(server.BaseUri, token);
        var serverLists = _collections.ListServerAsync(server.BaseUri, token);
        var profiles = _profiles.ListAsync(server.BaseUri, token);
        var (personalList, personalError) = await TryAsync(personal, "personal collections");
        var (serverList, serverError) = await TryAsync(serverLists, "server collections");
        var (profileList, _) = await TryAsync(profiles, "profiles");
        if (token.IsCancellationRequested)
        {
            // Another load took over.
            return;
        }
        if (personalError is not null && serverError is not null)
        {
            ClearWall();
            ErrorMessage = LibraryErrors.Describe(personalError);
            State = LibraryLoadState.Error;
            return;
        }
        var others = profileList?.Items.Where(p => p.Id != _session.ProfileId).ToList() ?? [];
        _otherProfiles = [.. others.Select(p => p.Name)];
        if (personalList is not null)
        {
            ShowPersonal(personalList, profileList?.Items ?? [], server.BaseUri);
        }
        else
        {
            OwnErrorMessage = LibraryErrors.Describe(personalError!);
        }
        // A one-profile login has nobody to share with.
        Subtitle = others.Count > 0 || _shared.Count > 0
            ? AppText.Get("web.collections.page.subtitleShared")
            : AppText.Get("web.collections.page.subtitle");
        if (serverList is not null)
        {
            Server.Show(server.BaseUri, serverList);
        }
        else
        {
            ServerErrorMessage = LibraryErrors.Describe(serverError!);
        }
        Arrange(anew: true);
        State = LibraryLoadState.Ready;

        async Task<(T? Value, Exception? Error)> TryAsync<T>(Task<T> call, string what) where T : class
        {
            try
            {
                return (await call, null);
            }
            catch (Exception ex) when (LibraryErrors.IsExpected(ex))
            {
                if (!token.IsCancellationRequested)
                {
                    _logger.LogWarning(ex, "Could not load the {What} of the Collections page", what);
                }
                return (null, ex);
            }
        }
    }

    /// <summary>The editor for a new collection of the profile's own, of the kind the New collection picker chose.</summary>
    [RelayCommand]
    private void NewCollection(string? kind) =>
        _navigation.NavigateTo(AppRoute.CollectionEditor, new CollectionEditorRouteParameter(null, kind ?? PersonalCollectionTypes.Manual));

    // The profile's own collections in listed order; other profiles' by owner, in the login's profile order, owners no
    // longer listed last.
    private void ShowPersonal(PersonalCollectionList list, IReadOnlyList<Profile> profiles, Uri server)
    {
        string? self = _session.ProfileId;
        var valid = list.Items.Where(c => !string.IsNullOrWhiteSpace(c.Id)).ToList();
        foreach (var collection in valid.Where(c => c.CreatorProfileId == self))
        {
            _ownCollections[collection.Id] = collection;
            _own.Add(CollectionCards.Of(collection, server));
        }
        int Position(string owner)
        {
            int index = profiles.ToList().FindIndex(p => p.Id == owner);
            return index < 0 ? profiles.Count : index;
        }
        var byOwner = valid.Where(c => c.CreatorProfileId != self)
            .GroupBy(c => c.CreatorProfileId, StringComparer.Ordinal)
            .OrderBy(g => Position(g.Key));
        foreach (var owned in byOwner)
        {
            string name = profiles.FirstOrDefault(p => p.Id == owned.Key)?.Name ?? AppText.Get("web.collections.personalOwnership.anotherProfile");
            _shared.AddRange(owned.Select(c => CollectionCards.Of(c, server, name)));
        }
        _personal.UnionWith(valid.Select(c => c.Id));
    }

    private (string? ServerId, string? ProfileId) Key() => (_session.ActiveServer?.Id, _session.ProfileId);
}
