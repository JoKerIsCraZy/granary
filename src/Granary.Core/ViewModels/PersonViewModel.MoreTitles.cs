using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Requests;
using Granary.Core.People;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Cards;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels;

// "More with Al Pacino": the person's movies and series the library does not have, under the filmography. Granary's own;
// Silo's clients have no such row, because the server lists only the library's titles of a person.
public sealed partial class PersonViewModel
{
    /// <summary>The cards the row shows at most, best known first; All, Movies and Series each show their own.</summary>
    public const int MaxMoreTitles = 60;

    /// <summary>The type of the row's cards: a TMDB title that only opens its page, with no actions of its own.</summary>
    public const string MoreTitleCardType = "person_title";

    /// <summary>
    /// The pages of the person's library titles read to leave them out of the row, 200 titles each. A listing that does not
    /// end within them leaves the row out: what was not read cannot be left out.
    /// </summary>
    internal const int MaxLibraryPages = 10;

    private readonly IPersonTitleSource _moreSource;
    private readonly RequestsFeature _requestsFeature;
    // The person's titles the library lacks, of every kind; the filter picks from them without another read.
    private IReadOnlyList<PersonTitle> _moreTitles = [];
    // The row was read for the person shown: Back does not read it again.
    private bool _hasReadMoreTitles;
    // Counts the row's reads: only the newest one's answer shows, when a refresh set off another beside it.
    private int _moreTitlesRead;

    /// <summary>The row's cards; empty leaves the row out.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMoreTitles))]
    public partial IReadOnlyList<MediaCard> MoreTitles { get; private set; } = [];

    public bool HasMoreTitles => MoreTitles.Count > 0;

    /// <summary>"More with Al Pacino".</summary>
    public string MoreTitlesHeading => AppText.Get("granary.person.moreWith", ("name", Name));

    /// <summary>The row's read in flight (for tests).</summary>
    internal Task LoadingMoreTitles { get; private set; } = Task.CompletedTask;

    /// <summary>Opens the title's own page, where it can be requested.</summary>
    [RelayCommand]
    private void OpenMoreTitle(MediaCard? card)
    {
        if (card is not null && RequestCards.TitleOf(card.Id) is { } title)
        {
            _navigation.NavigateTo(AppRoute.Title, new TitleRouteParameter(title.MediaType, title.TmdbId, card.Title));
        }
    }

    /// <summary>
    /// Reads the row once per person shown. In this order, so that an installation without a key asks no one anything: a
    /// key is saved, the server takes the profile's requests (the cards open a title's request page), the source's titles,
    /// and only then the library's titles of the person, to leave them out. Whatever fails leaves the row out.
    /// </summary>
    private async Task LoadMoreTitlesAsync(Uri server, string id, Person person, CancellationToken token)
    {
        int read = ++_moreTitlesRead;
        try
        {
            if (!await _moreSource.IsAvailableAsync(token))
            {
                return;
            }
            await _requestsFeature.RefreshAsync(token);
            if (!_requestsFeature.IsEnabled || token.IsCancellationRequested)
            {
                return;
            }
            // Only what a card can open: a movie's or a series' request page, by a real id.
            IReadOnlyList<PersonTitle> titles = [.. (await _moreSource.ListAsync(person, token))
                .Where(title => title is { MediaType: "movie" or "series", TmdbId: > 0 })];
            if (token.IsCancellationRequested)
            {
                return;
            }
            var missing = titles.Count == 0 ? titles : await WithoutLibraryTitlesAsync(server, id, titles, token);
            if (token.IsCancellationRequested || read != _moreTitlesRead)
            {
                return;
            }
            if (missing is null)
            {
                _logger.LogInformation("A person's library titles did not end within {Pages} pages: no row of titles outside the library", MaxLibraryPages);
            }
            _moreTitles = missing ?? [];
            _hasReadMoreTitles = true;
            ShowMoreTitles();
        }
        catch (Exception ex)
        {
            // Whatever went wrong, the page stands without the row; nothing is said once the page went or another person
            // took over.
            if (token.IsCancellationRequested)
            {
                return;
            }
            if (ApiFailureText.IsRequestFailure(ex))
            {
                _logger.LogWarning("Reading a person's titles outside the library failed: {Failure}", ApiFailureText.Describe(ex));
            }
            else
            {
                _logger.LogError(ex, "Reading a person's titles outside the library failed");
            }
        }
    }

    // Back to the person shown. A row read before stays, unless the source went since (the key was removed in Settings):
    // then it goes, and nothing is asked. A row whose read the page's leaving cut short, or that had no source yet, is
    // read now.
    private async Task ReturnToMoreTitlesAsync(Uri server, string id, Person person, CancellationToken token)
    {
        if (!_hasReadMoreTitles)
        {
            await LoadMoreTitlesAsync(server, id, person, token);
            return;
        }
        try
        {
            if (!await _moreSource.IsAvailableAsync(token) && !token.IsCancellationRequested)
            {
                ClearMoreTitles();
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The page went again.
        }
    }

    // A refresh gave the person a TMDB id they did not have, or another: the row is read for it. Any other change of the
    // person leaves the row as it is, so a refresh never asks the source twice for the same person.
    private void ReadMoreTitlesForNewId(Uri server, string id, Person? before, Person person, CancellationToken token)
    {
        if (before is not null && before.TmdbId != person.TmdbId && !token.IsCancellationRequested)
        {
            ClearMoreTitles();
            LoadingMoreTitles = LoadMoreTitlesAsync(server, id, person, token);
        }
    }

    // The titles the library does not have. The library's are read whole, apart from the grid's pages, which hold one
    // filter's first sixty: by TMDB id where the server names it on a card, else by name and year. Null when the
    // library's listing did not end within MaxLibraryPages: a row made from part of it could name titles the library has.
    private async Task<IReadOnlyList<PersonTitle>?> WithoutLibraryTitlesAsync(Uri server, string id, IReadOnlyList<PersonTitle> titles,
        CancellationToken token)
    {
        var ids = new HashSet<(string MediaType, long TmdbId)>();
        // The library's titles that name no TMDB id, by kind and name, with their years.
        var names = new Dictionary<(string MediaType, string Name), List<int?>>();
        var query = CatalogQuery.ForPerson(id) with { Limit = CatalogQuery.MaximumLimit };
        string? cursor = null;
        for (int page = 0; page < MaxLibraryPages; page++)
        {
            var answer = await _catalog.BrowseAsync(server, query.WithCursor(cursor), token);
            foreach (var item in answer.Items.Where(item => item.Type is CatalogItemTypes.Movie or CatalogItemTypes.Series))
            {
                if (long.TryParse(item.TmdbId, NumberStyles.None, CultureInfo.InvariantCulture, out long tmdbId) && tmdbId > 0)
                {
                    ids.Add((item.Type, tmdbId));
                }
                else if (NameKey(item.Title) is { Length: > 0 } name)
                {
                    if (!names.TryGetValue((item.Type, name), out var years))
                    {
                        names[(item.Type, name)] = years = [];
                    }
                    years.Add(item.Year);
                }
            }
            cursor = answer.NextCursor;
            if (cursor is null)
            {
                break;
            }
        }
        if (cursor is not null)
        {
            return null;
        }
        return [.. titles.Where(title => !ids.Contains((title.MediaType, title.TmdbId))
            && !HasName(names, title, title.Title) && !HasName(names, title, title.OriginalTitle))];
    }

    // A library title without a TMDB id (an older server, or an unmatched item) is the same by its name, in TMDB's
    // language or the title's own, and a year at most one apart (a festival year against the release's).
    private static bool HasName(Dictionary<(string MediaType, string Name), List<int?>> names, PersonTitle title, string? name) =>
        names.Count > 0 && NameKey(name) is { Length: > 0 } key && names.TryGetValue((title.MediaType, key), out var years)
        && years.Any(libraryYear => libraryYear is not int known || title.Year is not int year || Math.Abs(known - year) <= 1);

    // A name as it is compared: its letters and digits, lower case.
    private static string NameKey(string? name) =>
        name is null ? "" : string.Concat(name.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    // The row for the filter picked: the best known of that kind.
    private void ShowMoreTitles()
    {
        string kind = Filter.Value;
        MoreTitles = [.. _moreTitles
            .Where(title => kind == All.Value || title.MediaType == kind)
            .Take(MaxMoreTitles)
            .Select(MoreTitleCard)];
    }

    private void ClearMoreTitles()
    {
        _moreTitles = [];
        _hasReadMoreTitles = false;
        MoreTitles = [];
    }

    // As the watchlist's card of a title the library lacks: "MOVIE · 1995" under the name, then who they play or what they did.
    private static MediaCard MoreTitleCard(PersonTitle title)
    {
        string type = RequestText.MediaTypeLabel(title.MediaType);
        string year = title.Year is int y ? y.ToString(CultureInfo.InvariantCulture) : "";
        string? role = title.Character is { } character ? AppText.Get("granary.person.asCharacter", ("character", character)) : title.Job;
        string kind = year.Length > 0 ? $"{type} · {year}" : type;
        return new MediaCard(RequestCards.IdOf(title.MediaType, title.TmdbId), MoreTitleCardType, title.Title)
        {
            Shape = MediaCardShape.Poster,
            Subtitle = year.Length > 0 ? $"{AppText.Upper(type)} · {year}" : AppText.Upper(type),
            Caption = role,
            Links = CardLinks.TitleAndSubtitle,
            ImageUrl = TmdbImages.Poster(title.PosterPath),
            AccessibleLines = role is null ? kind : $"{kind}, {role}",
        };
    }
}
