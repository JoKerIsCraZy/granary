using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Catalog;
using Granary.Core.Auth;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Cards;
using Granary.Core.ViewModels.Collections;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels;

// The profile's own collections' ⋯ menu, as the web's list card: Edit collection, Show to other profiles, Delete….
public sealed partial class CollectionsViewModel : ICardMenuSource
{
    private readonly Dictionary<string, PersonalCollection> _ownCollections = new(StringComparer.Ordinal);
    private IReadOnlyList<string> _otherProfiles = [];

    /// <summary>"Shown to other profiles", "Collection deleted", or what failed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string Notice { get; private set; } = "";

    [ObservableProperty]
    public partial bool NoticeFailed { get; private set; }

    public bool HasNotice => Notice.Length > 0;

    public IReadOnlyList<CardMenuEntry> EntriesFor(MediaCard card)
    {
        ArgumentNullException.ThrowIfNull(card);
        if (OwnOf(card) is not { } collection)
        {
            return [];
        }
        // The editor takes manual and smart collections; a synced list is changed where it syncs from.
        List<CardMenuEntry> entries = collection.IsManual || collection.IsSmart
            ? [new(AppText.Get("web.collections.admin.editCollection"), EditCollectionCommand)]
            : [];
        if (_otherProfiles.Count > 0)
        {
            entries.Add(new(AppText.Get("web.collections.copy.showToOtherProfilesLabel"), ToggleSharingCommand, collection.IsShared));
        }
        entries.Add(new(AppText.Get("web.collections.actions.delete"), DeleteCollectionCommand));
        return entries;
    }

    [RelayCommand]
    private void EditCollection(MediaCard? card)
    {
        if (OwnOf(card) is { } collection && (collection.IsManual || collection.IsSmart))
        {
            _navigation.NavigateTo(AppRoute.CollectionEditor, new CollectionEditorRouteParameter(collection.Id));
        }
    }

    /// <summary>Shares the collection with the login's other profiles at once, or stops sharing it after asking.</summary>
    [RelayCommand]
    private async Task ToggleSharingAsync(MediaCard? card)
    {
        if (OwnOf(card) is not { } collection
            || _session is not { State: SessionState.Ready, ActiveServer: { } server })
        {
            return;
        }
        bool share = !collection.IsShared;
        if (!share && !await _confirmation.AskAsync(AppText.Get("web.collections.page.stopSharingTitle", ("name", collection.Name)),
                CollectionEditorText.UnshareConsequence(_otherProfiles), AppText.Get("web.collections.page.stopSharing")))
        {
            return;
        }
        Notice = "";
        try
        {
            var read = await _collections.GetAsync(server.BaseUri, collection.Id);
            var change = CollectionDraft.Of(read.Value) with { IsShared = share };
            await _collections.UpdateAsync(server.BaseUri, collection.Id, read.Version, change.ToUpdate());
            // The collection as read now, with the list's poster, which a single collection's answer leaves out.
            Replace(read.Value with { IsShared = share, PosterUrl = collection.PosterUrl }, server.BaseUri);
            Say(share ? AppText.Get("web.collections.toast.sharedWithProfiles") : AppText.Get("web.collections.toast.notShared"), failed: false);
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex))
        {
            _logger.LogWarning(ex, "Could not change a collection's sharing");
            Say(ex is SiloApiException { Status: 412 } ? CollectionEditorText.Stale : AppText.Get("web.collections.toast.sharingFailed"), failed: true);
        }
    }

    /// <summary>Deletes the collection after asking, at the version it has now.</summary>
    [RelayCommand]
    private async Task DeleteCollectionAsync(MediaCard? card)
    {
        if (OwnOf(card) is not { } collection
            || _session is not { State: SessionState.Ready, ActiveServer: { } server })
        {
            return;
        }
        Notice = "";
        try
        {
            var read = await _collections.GetAsync(server.BaseUri, collection.Id);
            if (!await _confirmation.AskAsync(AppText.Get("web.collections.pageActions.deleteTitle", ("name", collection.Name)),
                CollectionEditorText.DeleteDescription(read.Value.IsShared), AppText.Get("web.collections.deleteDialog.delete")))
            {
                return;
            }
            await _collections.DeleteAsync(server.BaseUri, collection.Id, read.Version);
            _ownCollections.Remove(collection.Id);
            _own.RemoveAll(c => c.Id == collection.Id);
            Arrange(anew: false);
            Say(AppText.Get("web.common.toast.collections.deleted"), failed: false);
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex))
        {
            _logger.LogWarning(ex, "Could not delete a collection");
            Say(ex is SiloApiException { Status: 412 } ? CollectionEditorText.Stale : AppText.Get("web.common.toast.collections.deleteFailed"), failed: true);
        }
    }

    [RelayCommand]
    private void DismissNotice() => Notice = "";

    // The profile's own collection behind a card; none for a shared or server one, whatever its id.
    private PersonalCollection? OwnOf(MediaCard? card) =>
        card?.Type == CollectionCards.PersonalType ? _ownCollections.GetValueOrDefault(card.Id) : null;

    private void Replace(PersonalCollection collection, Uri server)
    {
        _ownCollections[collection.Id] = collection;
        int index = _own.FindIndex(c => c.Id == collection.Id);
        if (index >= 0)
        {
            _own[index] = CollectionCards.Of(collection, server);
            Arrange(anew: false);
        }
    }

    private void Say(string notice, bool failed)
    {
        NoticeFailed = failed;
        Notice = notice;
    }
}
