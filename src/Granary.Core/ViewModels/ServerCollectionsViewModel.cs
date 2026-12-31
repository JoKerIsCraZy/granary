using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Abstractions;
using Granary.Core.Api.Catalog;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Cards;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels;

/// <summary>
/// The server's collections on the Collections page's wall, as the web's <c>useServerCollectionCards</c>.
/// <c>GET /api/v2/collections/server</c> carries only each library's first few; the rest come from the libraries'
/// Collections tabs, which list the same collections in the same order. A picked library loads its rest straight away. All
/// of them, or a lone library, load one library's rest at a time, each time the end of the wall comes into view or Load
/// more is pressed. Every library's first few come before any library's rest, and each collection shows once: one in
/// several libraries opens across all of them.
/// </summary>
public sealed partial class ServerCollectionsViewModel : ObservableObject
{
    private readonly LibraryPageApi _pages;
    private readonly INavigationService _navigation;
    private readonly ILogger _logger;
    // Each library's whole list, once read.
    private readonly Dictionary<string, IReadOnlyList<LibraryCollectionCard>> _rests = new(StringComparer.Ordinal);
    // The libraries whose rest All asked for, one per end of the grid.
    private readonly HashSet<string> _requested = new(StringComparer.Ordinal);
    private readonly HashSet<string> _loading = new(StringComparer.Ordinal);
    private readonly HashSet<string> _failed = new(StringComparer.Ordinal);
    // The library each card opens in; null for a collection in several.
    private readonly Dictionary<string, string?> _libraryOf = new(StringComparer.Ordinal);
    private Uri? _server;
    // What the wall's filter takes: every library's collections, one library's, or none.
    private bool _taken = true;
    private string? _picked;
    private CancellationTokenSource _run = new();

    public ServerCollectionsViewModel(LibraryPageApi pages, INavigationService navigation, ILogger logger)
    {
        _pages = pages;
        _navigation = navigation;
        _logger = logger;
    }

    /// <summary>The collections the filter takes, as far as they are loaded.</summary>
    public IReadOnlyList<MediaCard> Cards { get; private set; } = [];

    /// <summary><see cref="Cards"/> are others now.</summary>
    public event EventHandler? CardsChanged;

    /// <summary>The libraries that have server collections, in the server's order.</summary>
    public IReadOnlyList<ServerCollectionLibrary> Libraries { get; private set; } = [];

    /// <summary>There is a library whose rest has not been asked for yet.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadMoreCommand))]
    public partial bool CanLoadMore { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadMoreCommand))]
    public partial bool IsLoadingMore { get; private set; }

    /// <summary>"Couldn't load every collection in Filme.", or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFailure))]
    public partial string FailureText { get; private set; } = "";

    public bool HasFailure => FailureText.Length > 0;

    /// <summary>Takes a fresh answer of <c>GET /api/v2/collections/server</c>.</summary>
    public void Show(Uri server, ServerCollectionList list)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(list);
        Clear();
        _server = server;
        Libraries = [.. list.Libraries.Where(l => l.LibraryId.Length > 0 && l.Collections.Count > 0)];
        Refresh();
    }

    /// <summary>What the wall's filter shows of the server's collections.</summary>
    /// <param name="taken">Whether it shows any: not under Mine or Shared.</param>
    /// <param name="libraryId">The one library picked, or null for all of them.</param>
    public void Take(bool taken, string? libraryId)
    {
        if (_taken != taken || _picked != libraryId)
        {
            _taken = taken;
            _picked = libraryId;
            Refresh();
        }
    }

    /// <summary>Forgets the lists and stops their loads.</summary>
    public void Clear()
    {
        var previous = _run;
        _run = new CancellationTokenSource();
        previous.Cancel();
        previous.Dispose();
        _server = null;
        Libraries = [];
        _taken = true;
        _picked = null;
        _rests.Clear();
        _requested.Clear();
        _loading.Clear();
        _failed.Clear();
        _libraryOf.Clear();
        Cards = [];
        CanLoadMore = false;
        IsLoadingMore = false;
        FailureText = "";
    }

    [RelayCommand(CanExecute = nameof(CanPressLoadMore))]
    private void LoadMore()
    {
        if (Next() is { } next)
        {
            _requested.Add(next.LibraryId);
            Refresh();
        }
    }

    /// <summary>Tries the libraries whose whole list failed again.</summary>
    [RelayCommand]
    private void Retry()
    {
        _failed.Clear();
        Refresh();
    }

    [RelayCommand]
    private void Open(MediaCard? card)
    {
        if (card is { IsPlaceholder: false } && _libraryOf.TryGetValue(card.Id, out string? libraryId))
        {
            _navigation.NavigateTo(AppRoute.Collection, new CollectionRouteParameter(CatalogSources.LibraryCollection, card.Id, card.Title, libraryId));
        }
    }

    private bool CanPressLoadMore() => CanLoadMore && !IsLoadingMore;

    // The libraries in view: the picked one, all, or none. All of them, or a lone one, load on scroll.
    private IReadOnlyList<ServerCollectionLibrary> InView(out bool loadsOnScroll)
    {
        var picked = Libraries.FirstOrDefault(l => l.LibraryId == _picked);
        loadsOnScroll = picked is null;
        return !_taken ? [] : picked is null ? Libraries : [picked];
    }

    private bool IsAsked(ServerCollectionLibrary library, bool loadsOnScroll) =>
        library.IsCutShort && (!loadsOnScroll || _requested.Contains(library.LibraryId));

    // The library whose rest All asks for next.
    private ServerCollectionLibrary? Next()
    {
        var inView = InView(out bool loadsOnScroll);
        return loadsOnScroll ? inView.FirstOrDefault(l => l.IsCutShort && !_requested.Contains(l.LibraryId)) : null;
    }

    // Lays out the cards in view and starts the loads they wait for.
    private void Refresh()
    {
        if (_server is not { } server)
        {
            return;
        }
        var inView = InView(out bool loadsOnScroll);
        var parts = inView.Select(l => (Library: l, First: l.Collections, More: RestOf(l, loadsOnScroll))).ToList();
        // A collection in several libraries opens across all of them.
        var libraries = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (_, first, more) in parts)
        {
            foreach (string id in first.Concat(more).Select(c => c.Id).Distinct(StringComparer.Ordinal))
            {
                libraries[id] = libraries.GetValueOrDefault(id) + 1;
            }
        }
        _libraryOf.Clear();
        var cards = new List<MediaCard>();
        foreach (var (library, collections) in parts.Select(p => (p.Library, p.First)).Concat(parts.Select(p => (p.Library, p.More))))
        {
            foreach (var collection in collections)
            {
                // A card without an id could not be opened.
                if (string.IsNullOrWhiteSpace(collection.Id) || !_libraryOf.TryAdd(collection.Id, libraries[collection.Id] > 1 ? null : library.LibraryId))
                {
                    continue;
                }
                cards.Add(CollectionCards.Of(collection, server));
            }
        }
        Cards = cards;
        CanLoadMore = Next() is not null;
        var waiting = inView.Where(l => IsAsked(l, loadsOnScroll) && !_rests.ContainsKey(l.LibraryId)
            && !_loading.Contains(l.LibraryId) && !_failed.Contains(l.LibraryId)).ToList();
        foreach (var library in waiting)
        {
            _ = LoadRestAsync(server, library);
        }
        IsLoadingMore = inView.Any(l => _loading.Contains(l.LibraryId));
        var failed = inView.Where(l => _failed.Contains(l.LibraryId)).Select(l => l.LibraryName).ToList();
        FailureText = failed.Count == 0 ? "" : AppText.Get("granary.collections.libraryFailed", "libraries", TextList.And(failed));
        CardsChanged?.Invoke(this, EventArgs.Empty);
    }

    // The collections a library adds to its first few, once its whole list is read and asked for.
    private IReadOnlyList<LibraryCollectionCard> RestOf(ServerCollectionLibrary library, bool loadsOnScroll)
    {
        if (!IsAsked(library, loadsOnScroll) || !_rests.TryGetValue(library.LibraryId, out var full))
        {
            return [];
        }
        var first = library.Collections.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        return [.. full.Where(c => !first.Contains(c.Id))];
    }

    // Started without awaiting: whatever goes wrong shows as a library that failed, which Retry asks again.
    private async Task LoadRestAsync(Uri server, ServerCollectionLibrary library)
    {
        var token = _run.Token;
        _loading.Add(library.LibraryId);
        try
        {
            var tab = await _pages.GetCollectionsAsync(server, library.LibraryId, token);
            if (token.IsCancellationRequested)
            {
                return;
            }
            _rests[library.LibraryId] = [.. tab.Collections.Select(c => new LibraryCollectionCard
            {
                Id = c.Id,
                Title = c.Title,
                PosterUrl = c.PosterUrl,
                ItemCount = c.ItemCount,
            })];
        }
        catch (Exception ex)
        {
            if (token.IsCancellationRequested)
            {
                // The page loaded again; its own loads show it.
                return;
            }
            _logger.LogWarning(ex, "Could not load the server collections of a library");
            _failed.Add(library.LibraryId);
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                _loading.Remove(library.LibraryId);
            }
        }
        if (!token.IsCancellationRequested)
        {
            Refresh();
        }
    }
}
