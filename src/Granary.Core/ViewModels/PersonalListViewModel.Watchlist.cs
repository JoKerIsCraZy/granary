using Granary.Core.Api.Catalog;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Cards;

namespace Granary.Core.ViewModels;

// A title taken off the watchlist from a card leaves the watchlist at once, as the apps' watchlist screens drop it
// (Android's PersonalListViewModel hides a title whose removal is current, Apple's WatchlistView removes it from its items),
// whichever row's card it was. A refused removal puts it back in its place and says so in the web's toast words. The
// title's page changes the watchlist without a card: the list is read again when it shows after that (ViewerStateChanges).
public sealed partial class PersonalListViewModel
{
    // The titles taken off from a card whose removal is still on its way, with where the grid took them out; none when
    // the list was read again since.
    private readonly Dictionary<string, (CardChange Change, GridRemoval? Removal)> _takenOff = new(StringComparer.Ordinal);
    private bool _followsCards;

    /// <summary>The watchlist itself (not a collection).</summary>
    public bool IsWatchlist => Source == CatalogSources.Watchlist && _collection is null;

    /// <summary>A removal from the watchlist failed: the line over its posters says so.</summary>
    public bool ShowsWatchlistNotice => IsWatchlist && HasRemovalNotice;

    // Only while the watchlist shows: the card actions live as long as the app, and must not keep a page away in memory.
    private void FollowCards()
    {
        if (_cardActions is null || _followsCards)
        {
            return;
        }
        _followsCards = true;
        _cardActions.ChangeStarted += OnCardChangeStarted;
        _cardActions.ChangeAnswered += OnCardChangeAnswered;
    }

    private void StopFollowingCards()
    {
        if (!_followsCards)
        {
            return;
        }
        _followsCards = false;
        _cardActions!.ChangeStarted -= OnCardChangeStarted;
        _cardActions.ChangeAnswered -= OnCardChangeAnswered;
        if (_takenOff.Count > 0)
        {
            // Their answers come while nobody follows them: the next visit reads the list again.
            _takenOff.Clear();
            _loadedVersion = -1;
        }
    }

    // Only a removal from the watchlist itself: a card's other changes (a watched mark) leave the title where it is.
    private void OnCardChangeStarted(object? sender, CardChange change)
    {
        if (!IsWatchlist || !change.LeavesWatchlist || _takenOff.ContainsKey(change.ContentId)
            || Grid.Remove(change.ContentId) is not { } removal)
        {
            return;
        }
        _takenOff[change.ContentId] = (change, removal);
        RemovalNotice = "";
    }

    // Only the removal's own answer: another change of the same title answering meanwhile leaves it waiting.
    private void OnCardChangeAnswered(object? sender, CardChangeAnswer answer)
    {
        var change = answer.Change;
        if (!_takenOff.TryGetValue(change.ContentId, out var taken) || !ReferenceEquals(taken.Change, change))
        {
            return;
        }
        _takenOff.Remove(change.ContentId);
        if (answer.Succeeded)
        {
            // Taken out of the listing shown: one the grid started since (a Retry, a refused cursor, another sort) may still
            // have the title. A listing still on its way, read before the removal went through, may show it when it lands:
            // then the next visit reads the list again.
            bool isOut = taken.Removal is { } removal && Grid.Settle(removal);
            if (!isOut && Grid.IsReady && Grid.Remove(change.ContentId) is { } current)
            {
                isOut = Grid.Settle(current);
            }
            if (isOut)
            {
                TakeOwnChange();
            }
            return;
        }
        if (taken.Removal is { } refused)
        {
            Grid.Restore(refused);
        }
        RemovalFailed = true;
        RemovalNotice = AppText.Get("web.common.toast.watchlist.updateFailed");
        // A request that failed on its way back may have gone through: the next visit asks the server.
        _loadedVersion = -1;
    }

    // A new listing shows what the server had when it was read: the removals still on its way are taken from it when
    // they go through, and need nothing put back when they fail.
    private void ForgetGridRemovals()
    {
        foreach (var (contentId, taken) in _takenOff.ToList())
        {
            _takenOff[contentId] = (taken.Change, null);
        }
    }

    // The removal was told to everyone (ViewerStateChanges) just before its answer came here. The grid already shows it,
    // so when nothing else changed since the list was read, the next visit need not read it again.
    private void TakeOwnChange()
    {
        if (_changes is { } changes && changes.Version == _loadedVersion + 1)
        {
            _loadedVersion = changes.Version;
        }
    }
}
