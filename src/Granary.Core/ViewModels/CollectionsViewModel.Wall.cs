using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Abstractions;
using Granary.Core.Api.Catalog;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Cards;

namespace Granary.Core.ViewModels;

// The wall, as the web's: one grid of the profile's own collections, the ones shared with it and the server's, in that order,
// and the pills that say which of them it shows.
public sealed partial class CollectionsViewModel
{
    /// <summary>What the wall shows: everything, or the collections one of these names, or one library's.</summary>
    public const string ShowsAll = "all";
    public const string ShowsMine = "mine";
    public const string ShowsShared = "shared";
    public const string ShowsServer = "server";
    private const string LibraryPrefix = "library:";

    // The web's skeleton cards while the lists load.
    private const int SkeletonCards = 8;

    private string _show = ShowsAll;
    private bool _arranging;

    /// <summary>The collections the filter shows; skeleton cards while the page loads.</summary>
    public ObservableCollection<MediaCard> Wall { get; } = [];

    /// <summary>All, Mine, Shared, Server and each library; empty while only the profile's own exist.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFilters))]
    public partial IReadOnlyList<PillOption> Filters { get; private set; } = [];

    [ObservableProperty]
    public partial PillOption? SelectedFilter { get; set; }

    /// <summary>What a screen reader calls the wall: "Your collections", "Filme collections".</summary>
    [ObservableProperty]
    public partial string WallLabel { get; private set; } = "";

    /// <summary>One line in place of a wall with nothing on it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEmptyText))]
    public partial string EmptyText { get; private set; } = "";

    public bool HasFilters => Filters.Count > 0;

    public bool HasEmptyText => EmptyText.Length > 0;

    partial void OnSelectedFilterChanged(PillOption? value)
    {
        if (!_arranging && value is not null && value.Value != _show)
        {
            _show = value.Value;
            Arrange(anew: true);
        }
    }

    /// <summary>Asks for more of the server's collections once the end of the wall is in view.</summary>
    [RelayCommand]
    private void ShowViewport(GridViewport? viewport)
    {
        if (viewport is not null && Wall.Count > 0 && (viewport.IsAtEnd || viewport.Last >= Wall.Count - 1) && Server.LoadMoreCommand.CanExecute(null))
        {
            Server.LoadMoreCommand.Execute(null);
        }
    }

    /// <summary>Opens a collection's titles.</summary>
    [RelayCommand]
    private void Open(MediaCard? card)
    {
        if (card is null or { IsPlaceholder: true })
        {
            return;
        }
        if (card.Type == CollectionCards.PersonalType)
        {
            _navigation.NavigateTo(AppRoute.Collection, new CollectionRouteParameter(CatalogSources.UserCollection, card.Id, card.Title));
        }
        else
        {
            Server.OpenCommand.Execute(card);
        }
    }

    // While the lists load: no pills, and skeletons in place of the cards.
    private void ShowSkeletons()
    {
        ClearWall();
        for (int i = 0; i < SkeletonCards; i++)
        {
            Wall.Add(MediaCard.Placeholder);
        }
    }

    private void ClearWall()
    {
        _arranging = true;
        Filters = [];
        SelectedFilter = null;
        _arranging = false;
        EmptyText = "";
        Wall.Clear();
    }

    /// <summary>The pills for what there is, and the cards the picked one shows.</summary>
    /// <param name="anew">The wall starts over from its top; otherwise the cards that stay keep their place.</param>
    private void Arrange(bool anew)
    {
        var libraries = Server.Libraries;
        var picked = libraries.Count > 1 ? libraries.FirstOrDefault(l => LibraryPrefix + l.LibraryId == _show) : null;
        bool exists = _show is ShowsAll or ShowsMine || _show == ShowsShared && _shared.Count > 0 || _show == ShowsServer && libraries.Count > 0;
        if (!exists && picked is null)
        {
            _show = ShowsAll;
        }
        _arranging = true;
        var filters = FiltersFor(libraries);
        if (!Filters.SequenceEqual(filters))
        {
            Filters = filters;
        }
        SelectedFilter = Filters.FirstOrDefault(option => option.Value == _show);
        // Before the wall is laid out: the server's cards say themselves when they change, which lays it out again.
        Server.Take(_show is ShowsAll or ShowsServer || picked is not null, picked?.LibraryId);
        _arranging = false;
        WallLabel = _show switch
        {
            ShowsMine => AppText.Get("web.collections.page.wallMine"),
            ShowsShared => AppText.Get("web.collections.page.wallShared"),
            ShowsServer => AppText.Get("web.collections.page.wallServer"),
            _ when picked is not null => AppText.Get("web.collections.page.wallLibrary", ("library", picked.LibraryName)),
            _ => AppText.Get("web.collections.page.wallAll"),
        };
        LayOut(anew);
        // A list that failed is not an empty one.
        EmptyText = _show switch
        {
            ShowsMine when _own.Count == 0 && !HasOwnError => AppText.Get("web.collections.page.emptyMine"),
            ShowsAll when Wall.Count == 0 && !HasOwnError && !HasServerError => AppText.Get("web.collections.page.emptyAll"),
            _ => "",
        };
    }

    private IReadOnlyList<PillOption> FiltersFor(IReadOnlyList<ServerCollectionLibrary> libraries)
    {
        if (_shared.Count == 0 && libraries.Count == 0)
        {
            return [];
        }
        // A collection can be in several libraries, so only a lone library's total counts the server's.
        int? server = libraries.Count > 1 ? null : libraries.Sum(l => l.TotalCount);
        List<PillOption> filters =
        [
            new(ShowsAll, AppText.Get("web.collections.page.filterAll"), _own.Count + _shared.Count + server),
            new(ShowsMine, AppText.Get("web.collections.page.filterMine"), _own.Count),
        ];
        if (_shared.Count > 0)
        {
            filters.Add(new(ShowsShared, AppText.Get("web.collections.page.filterShared"), _shared.Count));
        }
        if (libraries.Count > 0)
        {
            filters.Add(new(ShowsServer, AppText.Get("web.collections.page.filterServer"), server));
        }
        if (libraries.Count > 1)
        {
            filters.AddRange(libraries.Select((library, index) =>
                new PillOption(LibraryPrefix + library.LibraryId, library.LibraryName, library.TotalCount, IsSeparated: index == 0)));
        }
        return filters;
    }

    // More of the server's came, or a library's rest that had failed.
    private void OnServerCardsChanged(object? sender, EventArgs e)
    {
        if (!_arranging && IsReady)
        {
            LayOut(anew: false);
        }
    }

    // Cards that stay keep their place, so the grid does not scroll away under the viewer.
    private void LayOut(bool anew)
    {
        IReadOnlyList<MediaCard> cards =
        [
            .. _show is ShowsAll or ShowsMine ? _own : [],
            .. _show is ShowsAll or ShowsShared ? _shared : [],
            .. Server.Cards,
        ];
        if (anew)
        {
            Wall.Clear();
        }
        // By type too: a personal collection and a server's can have the same id.
        static (string Type, string Id) KeyOf(MediaCard card) => (card.Type, card.Id);
        var wanted = cards.Select(KeyOf).ToHashSet();
        for (int i = Wall.Count - 1; i >= 0; i--)
        {
            if (!wanted.Contains(KeyOf(Wall[i])))
            {
                Wall.RemoveAt(i);
            }
        }
        for (int i = 0; i < cards.Count; i++)
        {
            if (i >= Wall.Count || KeyOf(Wall[i]) != KeyOf(cards[i]))
            {
                Wall.Insert(i, cards[i]);
            }
            else if (Wall[i] != cards[i])
            {
                Wall[i] = cards[i];
            }
        }
        // Cards that moved were put in anew before their old place.
        while (Wall.Count > cards.Count)
        {
            Wall.RemoveAt(Wall.Count - 1);
        }
    }
}
