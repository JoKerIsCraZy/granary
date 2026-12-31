using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api;
using Granary.Core.Api.LiveTv;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>What the viewer marks: favorite channels and hidden collections, and what the page says about it.</summary>
public sealed partial class LiveTvViewModel
{
    // Of the profile that turned the star: another one can turn its own meanwhile.
    private readonly HashSet<((string? ServerId, string? ProfileId) Of, string ChannelId)> _savingFavorites = [];
    // The stars saved while the page is open, counted, each channel's last one with its count: a read asked for before a save may
    // answer after it, with the star as it was.
    private readonly Dictionary<string, (bool IsFavorite, int Count)> _savedStars = new(StringComparer.Ordinal);
    private int _starsSaved;
    private (string Id, string Name)? _hidden;

    /// <summary>"News is hidden from your guide." with Undo, or a mark that could not be saved; empty for none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotice))]
    public partial string Notice { get; private set; } = "";

    /// <summary>A second line under it, "Collections can show it again later.".</summary>
    [ObservableProperty]
    public partial string NoticeHint { get; private set; } = "";

    [ObservableProperty]
    public partial bool NoticeFailed { get; private set; }

    [ObservableProperty]
    public partial bool CanUndo { get; private set; }

    public bool HasNotice => Notice.Length > 0;

    /// <summary>The page is narrowed to a collection, which the profile can hide from its lists.</summary>
    public bool CanHideCollection => ActiveCollection is not null;

    bool IOnNowHost.IsSavingFavorite(string channelId) => _savingFavorites.Contains((Key(), channelId));

    [RelayCommand]
    private void DismissNotice() => ShowNotice("");

    // The star turns at once, on every card of the channel, and turns back if the server refuses.
    async Task IOnNowHost.SetFavoriteAsync(string channelId, bool favorite)
    {
        var key = Key();
        if (_server is not { } server || _session.ProfileId is not { } profile || !_savingFavorites.Add((key, channelId)))
        {
            return;
        }
        Turn(channelId, favorite);
        try
        {
            await WatchedAsync(SentAsync(_api.SetFavoriteAsync(server.BaseUri, channelId, favorite, profile)));
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex) || ex is ProfileChangedException)
        {
            _logger.LogWarning(ex, "Could not change a favorite channel");
            if (Key() == key)
            {
                Turn(channelId, !favorite);
                ShowNotice(BrowseFailureText.Describe(ex, AppText.Get("web.tv.favorite.saveFailed")), failed: true);
            }
            return;
        }
        finally
        {
            _savingFavorites.Remove((key, channelId));
        }
        if (Key() == key)
        {
            _savedStars[channelId] = (favorite, ++_starsSaved);
            // Also on cards made while it was being saved.
            Turn(channelId, favorite);
            await ReloadAfterOwnWriteAsync();
        }
    }

    // A channel as an answer has it that was asked for when so many stars were saved.
    private TvChannel WithSavedStar(TvChannel channel, int saved) =>
        _savedStars.TryGetValue(channel.Id, out var star) && star.Count > saved ? channel with { Favorite = star.IsFavorite } : channel;

    /// <summary>
    /// Hides the collection the page is narrowed to. The filter goes first, since a read of a hidden collection finds nothing;
    /// it comes back if the server refuses, unless the viewer has picked another meanwhile.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanHideCollection))]
    private async Task HideCollectionAsync()
    {
        if (ActiveCollection is not { } collection)
        {
            return;
        }
        var key = Key();
        Narrow(favorites: false, collection: null, group: null);
        int narrowed = _narrowed;
        if (await SetHiddenAsync(collection.Id, hidden: true) is not { } failure)
        {
            if (Key() == key)
            {
                _hidden = (collection.Id, collection.Name);
                ShowNotice(AppText.Get("web.tv.collections.hiddenToast", ("name", collection.Name)), AppText.Get("web.tv.collections.hiddenToastHint"), canUndo: true);
            }
            return;
        }
        if (Key() == key)
        {
            if (narrowed == _narrowed)
            {
                Narrow(favorites: false, collection.Id, group: null);
            }
            ShowNotice(BrowseFailureText.Describe(failure, AppText.Get("web.tv.collections.saveFailed")), failed: true);
        }
    }

    /// <summary>Shows the collection that was just hidden again.</summary>
    [RelayCommand]
    private async Task UndoAsync()
    {
        if (_hidden is not { } hidden)
        {
            return;
        }
        var key = Key();
        ShowNotice("");
        if (await SetHiddenAsync(hidden.Id, hidden: false) is not null && Key() == key)
        {
            ShowNotice(AppText.Get("web.tv.collections.undoFailed", ("name", hidden.Name)), failed: true);
        }
    }

    /// <summary>Every collection with its switch, hidden ones too, as the dialog lists them.</summary>
    public LiveTvCollectionsViewModel NewCollections() => new(
        async token => (await _api.ListCollectionsAsync(_server!.BaseUri, includeHidden: true, token)).Items,
        async (id, hidden) =>
        {
            var key = Key();
            var failure = await SetHiddenAsync(id, hidden);
            // Another profile's page may have come meanwhile, narrowed to the same collection.
            if (failure is null && hidden && CollectionId == id && Key() == key)
            {
                Narrow(favorites: false, collection: null, group: null);
            }
            return failure;
        }, _logger);

    /// <summary>The time zones to show the page's times in, as the dialog offers them.</summary>
    public LiveTvTimeZoneViewModel NewTimeZone() => new(_timeZone, Now, _logger);

    // Null when it was saved, else why not.
    private async Task<Exception?> SetHiddenAsync(string collectionId, bool hidden)
    {
        if (_server is not { } server || _session.ProfileId is not { } profile)
        {
            return null;
        }
        var key = Key();
        try
        {
            await WatchedAsync(SentAsync(_api.SetCollectionHiddenAsync(server.BaseUri, collectionId, hidden, profile)));
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex) || ex is ProfileChangedException)
        {
            _logger.LogWarning(ex, "Could not {Change} a channel collection", hidden ? "hide" : "show");
            return ex;
        }
        if (Key() == key)
        {
            await ReloadAfterOwnWriteAsync();
        }
        return null;
    }

    // The write moved the profile's lineup on: the next answer names the new one, and what was asked for before it is about
    // the old one.
    private Task ReloadAfterOwnWriteAsync()
    {
        _changes.NoteOwn();
        _revision = null;
        _lineupStamp++;
        foreach (var list in Lists())
        {
            list.Invalidate();
        }
        Guide?.Invalidate();
        Continue.Refresh();
        return ReloadLineupAsync();
    }

    private void Turn(string channelId, bool favorite)
    {
        foreach (var card in Lists().SelectMany(list => list.CardsOf(channelId)))
        {
            card.IsFavorite = favorite;
        }
        Guide?.TurnFavorite(channelId, favorite);
        Details?.TurnFavorite(channelId, favorite);
    }

    private void ShowNotice(string text, string hint = "", bool failed = false, bool canUndo = false)
    {
        if (!canUndo)
        {
            _hidden = null;
        }
        CanUndo = canUndo;
        NoticeFailed = failed;
        NoticeHint = hint;
        Notice = text;
    }

    private static async Task<bool> SentAsync(Task write)
    {
        await write;
        return true;
    }
}
