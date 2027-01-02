using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api;
using Granary.Core.Api.Catalog;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Detail;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels;

// The entries of the ⋯ menu that are not a button as well, as the web's ActionBar.tsx. Shuffle, the watchlist and Download have
// parts of their own; a Watch Party, a report and a request for seasons have view models beside the page's.
public sealed partial class ItemDetailViewModel
{
    private bool _isChangingInterest;

    /// <summary>What the last entry did ("Request submitted"), until the next action; empty for none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasActionNotice))]
    public partial string ActionNotice { get; private set; } = "";

    public bool HasActionNotice => ActionNotice.Length > 0;

    /// <summary>"Mark Unwatched" shows: a movie or an episode stopped part way, whose button says Mark Watched.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsMoreMenu))]
    public partial bool CanMarkUnwatched { get; private set; }

    /// <summary>"Not Interested" shows: a movie or a series whose state for this profile the server sent.</summary>
    [ObservableProperty]
    public partial bool CanMarkNotInterested { get; private set; }

    /// <summary>The server leaves the title out of the profile's recommendations.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NotInterestedLabel))]
    public partial bool IsNotInterested { get; private set; }

    public string NotInterestedLabel => IsNotInterested
        ? AppText.Get("web.detail.actions.showInRecommendations")
        : AppText.Get("web.detail.actions.notInterested");

    /// <summary>"Media Info" shows: a movie or an episode with a file.</summary>
    [ObservableProperty]
    public partial bool HasMediaInfo { get; private set; }

    /// <summary>What Media Info shows now, the file picked under the buttons open; null for a page without files.</summary>
    public MediaInfoSheet? MediaInfo() =>
        HasMediaInfo && _prePlayItem is { } item ? DetailMediaInfo.Sheet(item, Pickers.Version?.FileId) : null;

    /// <summary>Forgets where a title stopped part way was left, and that it was watched before.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task MarkUnwatchedAsync() => CanMarkUnwatched ? SetWatchedAsync(watched: false) : Task.CompletedTask;

    /// <summary>The series whose missing seasons can be asked for, by its TMDB id; null for any other page or while it loads.</summary>
    internal long? RequestableSeriesId =>
        State == ItemDetailState.Ready && _item is { Type: CatalogItemTypes.Series } series
        && long.TryParse(series.TmdbId, NumberStyles.None, CultureInfo.InvariantCulture, out long id) && id > 0 ? id : null;

    /// <summary>Says under the buttons what a dialog of the page did.</summary>
    internal void ShowNotice(string message)
    {
        ClearActionMessages();
        ActionNotice = message;
    }

    /// <summary>The message after an entry was closed.</summary>
    public void DismissActionNotice() => ActionNotice = "";

    /// <summary>Takes the title out of the profile's recommendations, or puts it back.</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ToggleNotInterestedAsync()
    {
        if (_serverBase is not { } server || !CanMarkNotInterested || _isChangingInterest)
        {
            return;
        }
        _isChangingInterest = true;
        int generation = _generation;
        bool marked = !IsNotInterested;
        ClearActionMessages();
        IsNotInterested = marked;
        try
        {
            await _catalog.SetNotInterestedAsync(server, _contentId, marked);
            ReportOwnChange();
            if (generation == _generation)
            {
                // The web's toast (useNotInterested); the menu's entry itself takes it back.
                ActionNotice = AppText.Get(marked ? "web.common.toast.notInterested.hidden" : "web.common.toast.notInterested.restored");
            }
        }
        catch (Exception ex) when (ApiFailureText.IsRequestFailure(ex))
        {
            _logger.LogWarning("Changing the not interested mark of {ItemId} failed: {Failure}", _contentId, ApiFailureText.Describe(ex));
            if (generation == _generation)
            {
                IsNotInterested = !marked;
                ActionError = AppText.Get("web.common.toast.notInterested.updateFailed");
            }
        }
        finally
        {
            _isChangingInterest = false;
        }
    }

    // What the last action said goes with the next one.
    private void ClearActionMessages()
    {
        ActionError = "";
        ActionNotice = "";
    }

    private void ShowNotInterested(CatalogItemDetail item)
    {
        CanMarkNotInterested = item is { Type: CatalogItemTypes.Movie or CatalogItemTypes.Series, UserState: not null };
        IsNotInterested = item.UserState?.NotInterested == true;
    }

    private void ShowMediaInfo() => HasMediaInfo = _prePlayItem is { Type: CatalogItemTypes.Movie or CatalogItemTypes.Episode };
}
