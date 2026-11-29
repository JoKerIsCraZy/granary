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
    // The titles taken out of the grid whose removal is still on its way.
    private readonly Dictionary<string, GridRemoval> _takenOff = new(StringComparer.Ordinal);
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
        _cardActions.Changed += OnCardChanged;
        _cardActions.ChangeAnswered += OnCardChangeAnswered;
    }

    private void StopFollowingCards()
    {
        if (!_followsCards)
        {
            return;
        }
        _followsCards = false;
        _cardActions!.Changed -= OnCardChanged;
        _cardActions.ChangeAnswered -= OnCardChangeAnswered;
        if (_takenOff.Count > 0)
        {
            // Their answers come while nobody follows them: the next visit reads the list again.
            _takenOff.Clear();
            _loadedVersion = -1;
        }
    }

    private void OnCardChanged(object? sender, string contentId)
    {
        if (!IsWatchlist || _takenOff.ContainsKey(contentId)
            || Grid.Cards.FirstOrDefault(c => !c.IsPlaceholder && c.Id == contentId) is not { } card
            || _cardActions!.StateOf(card).InWatchlist
            || Grid.Remove(contentId) is not { } removal)
        {
            return;
        }
        _takenOff[contentId] = removal;
        RemovalNotice = "";
    }

    private void OnCardChangeAnswered(object? sender, CardChangeAnswer answer)
    {
        if (!_takenOff.Remove(answer.ContentId, out var removal))
        {
            return;
        }
        bool isOff = !_cardActions!.StateOf(removal.Card).InWatchlist;
        if (answer.Succeeded && isOff)
        {
            Grid.Settle(removal);
            TakeOwnChange();
        }
        else if (!answer.Succeeded && !isOff)
        {
            Grid.Restore(removal);
            RemovalFailed = true;
            RemovalNotice = AppText.Get("web.common.toast.watchlist.updateFailed");
        }
        else
        {
            // Another change of the same title answered; the removal's own answer is still to come.
            _takenOff[answer.ContentId] = removal;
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
