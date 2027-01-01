using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Abstractions;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Images;
using Granary.Core.Settings;
using Granary.Core.ViewModels.Cards;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels;

/// <summary>
/// The Recommended tab: the library's landing rows as on Home (docs/api-contract.md, 7.1 and 7.3). Rows
/// with <c>total_count == 0</c> are left out; rows that came back without cards but with a positive count
/// are fetched on their own, at most <see cref="MaxConcurrentHydrations"/> at once, as Android does. Continue Watching and Next
/// Up blur an unwatched episode's still as the profile's <paramref name="spoilers"/> say (<see cref="ShowSpoilers"/>).
/// </summary>
public sealed partial class LibraryRowsViewModel(ILibraryCatalog catalog, INavigationService navigation, ILogger logger, Func<EpisodeSpoilers>? spoilers = null)
    : ObservableObject
{
    public const int MaxConcurrentHydrations = 4;

    private Uri? _server;
    private string? _libraryId;
    private ImageParameters _images = ImageParameters.None;
    private CancellationTokenSource _run = new();

    public ObservableCollection<LibraryRowViewModel> Rows { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoading), nameof(IsEmpty), nameof(HasError))]
    public partial LibraryLoadState State { get; private set; }

    [ObservableProperty]
    public partial string ErrorMessage { get; private set; } = "";

    public bool IsLoading => State == LibraryLoadState.Loading;

    public bool IsEmpty => State == LibraryLoadState.Empty;

    public bool HasError => State == LibraryLoadState.Error;

    /// <summary>Loads the rows of a library; a running load of other rows stops.</summary>
    public async Task LoadAsync(Uri server, string libraryId, ImageParameters images)
    {
        ArgumentNullException.ThrowIfNull(server);
        ArgumentException.ThrowIfNullOrEmpty(libraryId);
        ArgumentNullException.ThrowIfNull(images);
        var token = Restart();
        (_server, _libraryId, _images) = (server, libraryId, images);
        State = LibraryLoadState.Loading;
        try
        {
            var sections = await catalog.ListLibrarySectionsAsync(server, libraryId, images, token);
            if (token.IsCancellationRequested)
            {
                return;
            }
            var empty = new List<LibraryRowViewModel>();
            foreach (var section in sections.Sections.Where(s => s.TotalCount > 0))
            {
                var row = new LibraryRowViewModel(section.Id, SectionTitle.Shown(section), OpenCardCommand, ExploreAllCommandFor(section, libraryId));
                Fill(row, section, server);
                Rows.Add(row);
                if (!row.HasCards)
                {
                    empty.Add(row);
                }
            }
            ShowState(stillLoading: empty.Count > 0);
            var failure = await HydrateAsync(server, libraryId, images, empty, token);
            if (token.IsCancellationRequested)
            {
                return;
            }
            ShowState(stillLoading: false);
            if (State == LibraryLoadState.Empty && failure is not null)
            {
                // Not an empty library: none of its rows could be read.
                ShowError(failure);
            }
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex))
        {
            if (!token.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Could not load the rows of a library");
                ShowError(ex);
            }
        }
    }

    /// <summary>The profile's spoiler switches changed, or arrived after the rows: the cards of rows made otherwise are made again.</summary>
    public void ShowSpoilers()
    {
        if (_server is not { } server)
        {
            return;
        }
        var current = Spoilers;
        foreach (var row in Rows)
        {
            if (row.Source is { } section && row.MadeWith != current)
            {
                Fill(row, section, server);
            }
        }
    }

    /// <summary>Stops loading and forgets the rows.</summary>
    public void Reset()
    {
        Restart();
        _server = null;
        _libraryId = null;
        State = LibraryLoadState.Idle;
    }

    [RelayCommand]
    private Task RetryAsync() =>
        _server is { } server && _libraryId is { } libraryId ? LoadAsync(server, libraryId, _images) : Task.CompletedTask;

    [RelayCommand]
    private void OpenCard(MediaCard? card)
    {
        if (card is not null)
        {
            navigation.NavigateTo(AppRoute.Item, card.Id);
        }
    }

    private RelayCommand ExploreAllCommandFor(Section section, string libraryId) =>
        new(() => navigation.NavigateTo(AppRoute.Section, new SectionRouteParameter(section.Id, SectionTitle.Shown(section), libraryId)));

    private CancellationToken Restart()
    {
        var previous = _run;
        _run = new CancellationTokenSource();
        previous.Cancel();
        previous.Dispose();
        Rows.Clear();
        ErrorMessage = "";
        return _run.Token;
    }

    private void ShowError(Exception failure)
    {
        ErrorMessage = LibraryErrors.Describe(failure);
        State = LibraryLoadState.Error;
    }

    private void ShowState(bool stillLoading)
    {
        if (Rows.Any(r => r.HasCards))
        {
            State = LibraryLoadState.Ready;
        }
        else
        {
            State = stillLoading ? LibraryLoadState.Loading : LibraryLoadState.Empty;
        }
    }

    /// <summary>Fetches the cards of each row; answers the last failure, or null when none failed.</summary>
    private async Task<Exception?> HydrateAsync(Uri server, string libraryId, ImageParameters images, IReadOnlyList<LibraryRowViewModel> rows, CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
        {
            return null;
        }
        using var gate = new SemaphoreSlim(MaxConcurrentHydrations);
        var failures = await Task.WhenAll(rows.Select(row => HydrateRowAsync(server, libraryId, images, row, gate, cancellationToken)));
        return failures.LastOrDefault(f => f is not null);
    }

    private async Task<Exception?> HydrateRowAsync(Uri server, string libraryId, ImageParameters images, LibraryRowViewModel row, SemaphoreSlim gate, CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var section = await catalog.GetLibrarySectionItemsAsync(server, libraryId, row.Id, images, cancellationToken);
            if (!cancellationToken.IsCancellationRequested)
            {
                Fill(row, section, server);
                ShowState(stillLoading: true);
            }
            return null;
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex))
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return null;
            }
            // The row stays hidden; the others still show.
            logger.LogWarning(ex, "Could not load the cards of a library row");
            return ex;
        }
        finally
        {
            gate.Release();
        }
    }

    private EpisodeSpoilers Spoilers => spoilers?.Invoke() ?? EpisodeSpoilers.Off;

    // Each row remembers the switches its cards were made with; the same cards again leave the row as it is.
    private void Fill(LibraryRowViewModel row, Section section, Uri server)
    {
        var current = Spoilers;
        List<MediaCard> cards = [.. section.Items.Select(item => MediaCardFactory.ForSection(section, item, server, current))];
        row.Source = section;
        row.MadeWith = current;
        if (!cards.SequenceEqual(row.Cards))
        {
            row.Cards = cards;
        }
    }
}
