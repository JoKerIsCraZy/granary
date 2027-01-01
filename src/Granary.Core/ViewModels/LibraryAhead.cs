using Granary.Core.Artwork;
using Granary.Core.ViewModels.Cards;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels;

/// <summary>
/// Reads what a library's page is about to show before the viewer opens it: the first libraries while the intro plays, and the
/// one the pointer or the keyboard comes to in the sidebar. A page nobody sees loads as the real one would, tab, sort and filters
/// included, and its answers stay with <see cref="KeptLibraryAnswers"/>, so one got ready a moment ago asks nothing again.
/// UI thread only.
/// </summary>
public sealed class LibraryAhead(Func<LibraryViewModel> open, IArtworkPrefetcher artwork, TimeProvider time, ILogger<LibraryAhead> logger)
{
    /// <summary>The libraries got ready as the app starts, the sidebar's first; the others wait for the pointer.</summary>
    public const int AtStart = 4;

    /// <summary>How long the pointer rests on a library before it is read: one it only passes on its way is not.</summary>
    public static readonly TimeSpan Rest = TimeSpan.FromMilliseconds(80);

    // What a large window shows of a listing, and of each row, as it opens.
    private const int GridPictures = 90;
    private const int RowPictures = 18;

    private readonly HashSet<string> _running = new(StringComparer.Ordinal);
    // Where the pointer is and where the focus is, each since it came there.
    private readonly Dictionary<PointedBy, Visit> _visits = [];

    /// <summary>The pointer or the focus came to a library: it is read once that has stayed for <see cref="Rest"/>.</summary>
    public async Task PointAtAsync(PointedBy by, string libraryId, double displayScale)
    {
        var visit = _visits[by] = new Visit(libraryId);
        await Task.Delay(Rest, time);
        if (ReferenceEquals(_visits.GetValueOrDefault(by), visit))
        {
            await PrepareAsync(libraryId, displayScale);
        }
    }

    /// <summary>It left the library; for another one that may have been said already.</summary>
    public void PointAway(PointedBy by, string libraryId)
    {
        if (_visits.GetValueOrDefault(by)?.LibraryId == libraryId)
        {
            _visits.Remove(by);
        }
    }

    /// <summary>The libraries one after another, so that they never crowd out what the viewer waits for.</summary>
    public async Task PrepareAsync(IEnumerable<string> libraryIds, double displayScale)
    {
        ArgumentNullException.ThrowIfNull(libraryIds);
        foreach (string library in libraryIds.ToList())
        {
            await PrepareAsync(library, displayScale);
        }
    }

    public async Task PrepareAsync(string libraryId, double displayScale)
    {
        if (!_running.Add(libraryId))
        {
            return;
        }
        LibraryViewModel? page = null;
        try
        {
            page = open();
            page.DisplayScale = displayScale;
            await page.ActivateAsync(libraryId);
            var cards = page.Recommended.Rows.SelectMany(row => row.Cards.Take(RowPictures))
                .Concat(page.Browse.Grid.Cards.Take(GridPictures));
            artwork.Prefetch([.. cards.Where(card => !card.IsPlaceholder).Select(card => card.ImageUrl).OfType<Uri>()]);
        }
        catch (Exception ex)
        {
            // Only time is lost: the page loads by itself when it is opened.
            logger.LogWarning(ex, "A library could not be got ready ahead");
        }
        finally
        {
            page?.Deactivate();
            _running.Remove(libraryId);
        }
    }

    private sealed class Visit(string libraryId)
    {
        public string LibraryId => libraryId;
    }
}

/// <summary>What came to an entry of the sidebar: the mouse can rest on one while the keyboard is on another.</summary>
public enum PointedBy
{
    Pointer,
    Focus,
}
