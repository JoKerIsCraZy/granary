using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.LiveTv;

// What the list is narrowed to (the web's useChannelTrayGroups.ts): all channels, the favorites, a collection, or one of the
// sources' own groups. Those can run to thousands, so they are behind one entry, and the one chosen stands as an entry of its own.
public sealed partial class ChannelTrayViewModel
{
    private IReadOnlyList<TvGroup> _sources = [];
    private int _groupReads;

    public ObservableCollection<ChannelGroupViewModel> Groups { get; } = [];

    /// <summary>The group chosen.</summary>
    [ObservableProperty]
    public partial ChannelGroupViewModel Group { get; private set; }

    /// <summary>The lineup's sources name groups: there is a way to them.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SourceCountText))]
    public partial bool HasSourceGroups { get; private set; }

    public string SourceCountText => AppText.Number(_sources.Count);

    /// <summary>The sources' groups stand in the place of the list, to pick one from.</summary>
    [ObservableProperty]
    public partial bool IsPicking { get; private set; }

    /// <summary>What <see cref="IsPicking"/> shows; null before.</summary>
    [ObservableProperty]
    public partial LiveTvPickerViewModel? Picker { get; private set; }

    /// <summary>A group was picked in the picker, which has closed: its entry takes the focus.</summary>
    public event EventHandler<ChannelGroupViewModel>? GroupPicked;

    /// <summary>The reads of the groups under way, for tests.</summary>
    internal Task ReadingGroups { get; private set; } = Task.CompletedTask;

    /// <summary>Narrows the list to a group; it starts again on the channel that plays, where the group holds it.</summary>
    public void Choose(ChannelGroupViewModel group)
    {
        ArgumentNullException.ThrowIfNull(group);
        IsPicking = false;
        // How the viewer browses is where the list opens next time.
        _parts.Choices.Remember(choice => choice with { ListsByGroup = group.Kind == ChannelGroupKind.Source });
        LetGoOfNumber();
        Show(group);
        if (Search.Trim().Length > 0)
        {
            // A search goes on looking in all channels.
            return;
        }
        OpenGroup(takesFocus: false);
    }

    /// <summary>Opens the way to the sources' groups, or closes it.</summary>
    [RelayCommand]
    private void TogglePicker()
    {
        if (IsPicking)
        {
            IsPicking = false;
            return;
        }
        string? chosen = Group.Kind == ChannelGroupKind.Source ? Group.Id : null;
        Picker = new LiveTvPickerViewModel([], _sources, null, chosen, entry =>
        {
            var group = entry.Group is { } name ? SourceGroup(name) : Groups[0];
            Choose(group);
            GroupPicked?.Invoke(this, group);
        }, isOfGroups: true);
        IsPicking = true;
    }

    /// <summary>Closes the groups without a pick; false when they are not open.</summary>
    public bool ClosePicker()
    {
        bool wasPicking = IsPicking;
        IsPicking = false;
        return wasPicking;
    }

    [MemberNotNull(nameof(Group))]
    private void InitializeGroups(string? source)
    {
        Groups.Add(new ChannelGroupViewModel(ChannelGroupKind.All, "", AppText.Get("web.tv.guide.all")));
        // Always there, so favorites are one step away even before the first one.
        Groups.Add(new ChannelGroupViewModel(ChannelGroupKind.Favorites, "", AppText.Get("web.tv.guide.favorites")));
        Group = source is null ? Groups[0] : SourceGroup(source);
        MarkGroup();
        ReadGroups();
    }

    private void OpenGroup(bool takesFocus) => List.Open(Group.Filter, new TvListPlace(Around: CurrentId), ChannelListAlign.Center, takesFocus);

    private void ShowAll()
    {
        IsPicking = false;
        Show(Groups[0]);
    }

    private void Show(ChannelGroupViewModel group)
    {
        Group = group;
        // The source group chosen before goes back behind the way to them.
        foreach (var other in Groups.Where(other => other.Kind == ChannelGroupKind.Source && other != group).ToList())
        {
            Groups.Remove(other);
        }
        MarkGroup();
    }

    private void MarkGroup()
    {
        foreach (var group in Groups)
        {
            group.IsActive = group == Group;
            group.IsChosen = group == Group && !IsSearching;
        }
    }

    // The entry of a source's group, made when there is none yet.
    private ChannelGroupViewModel SourceGroup(string name)
    {
        if (Groups.FirstOrDefault(group => group.Kind == ChannelGroupKind.Source && TvGroups.IsSame(group.Id, name)) is { } there)
        {
            return there;
        }
        var made = new ChannelGroupViewModel(ChannelGroupKind.Source, name, name)
        {
            Count = _sources.FirstOrDefault(source => TvGroups.IsSame(source.Name, name))?.ChannelCount,
        };
        Groups.Add(made);
        return made;
    }

    private void ReadGroups() => ReadingGroups = ReadGroupsAsync();

    // The counts, the collections and the sources' groups. One that cannot be read leaves what is known.
    private async Task ReadGroupsAsync()
    {
        int read = ++_groupReads;
        var token = _closing.Token;
        var all = QuietlyAsync(CountAsync(TvFilter.All, token));
        var favorites = QuietlyAsync(CountAsync(new TvFilter(FavoritesOnly: true), token));
        var collections = QuietlyAsync(_parts.Api.ListCollectionsAsync(Server, includeHidden: false, token)!);
        var sources = QuietlyAsync(TvGroups.ReadAllAsync(cursor => _parts.Api.ListGroupsAsync(Server, cursor, token))!);
        await Task.WhenAll(all, favorites, collections, sources);
        if (read != _groupReads || token.IsCancellationRequested)
        {
            return;
        }
        Groups[0].Count = await all ?? Groups[0].Count;
        Groups[1].Count = await favorites ?? Groups[1].Count;
        ShowCollections(await collections);
        bool isGone = !Groups.Contains(Group);
        if (await sources is { } named)
        {
            _sources = named;
            HasSourceGroups = named.Count > 0;
            OnPropertyChanged(nameof(SourceCountText));
            if (Group.Kind == ChannelGroupKind.Source)
            {
                Group.Count = named.FirstOrDefault(source => TvGroups.IsSame(source.Name, Group.Id))?.ChannelCount;
                isGone = Group.Count is null;
            }
        }
        // A group that went away (a hidden collection, a source's group no longer listed) falls back to all.
        if (isGone)
        {
            ShowAll();
            if (!IsSearching)
            {
                OpenGroup(takesFocus: false);
            }
        }
    }

    // The entries keep their places, and with them the focus: only what changed is touched.
    private void ShowCollections(TvCollectionList? offered)
    {
        if (offered is null)
        {
            return;
        }
        const int Before = 2;
        foreach (var gone in Groups.Where(group => group.Kind == ChannelGroupKind.Collection && offered.Items.All(item => item.Id != group.Id)).ToList())
        {
            Groups.Remove(gone);
        }
        for (int at = 0; at < offered.Items.Count; at++)
        {
            var collection = offered.Items[at];
            var entry = Groups.FirstOrDefault(group => group.Kind == ChannelGroupKind.Collection && group.Id == collection.Id);
            if (entry is null)
            {
                entry = new ChannelGroupViewModel(ChannelGroupKind.Collection, collection.Id, collection.Name);
                Groups.Insert(Before + at, entry);
            }
            else if (Groups.IndexOf(entry) is var from && from != Before + at)
            {
                // Not Move: an ItemsRepeater takes no notice of one.
                Groups.RemoveAt(from);
                Groups.Insert(Before + at, entry);
            }
            entry.Name = collection.Name;
            entry.Count = collection.ChannelCount;
        }
    }

    private async Task<int?> CountAsync(TvFilter filter, CancellationToken token) =>
        (await _parts.Api.ListChannelsAsync(Server, filter, 1, token)).Position?.Total;

    private async Task<T?> QuietlyAsync<T>(Task<T?> read)
    {
        try
        {
            return await read;
        }
        catch (Exception ex) when (ex is OperationCanceledException or ProfileChangedException || LibraryErrors.IsExpected(ex))
        {
            if (!_closing.IsCancellationRequested)
            {
                _parts.Logger.LogWarning(ex, "Could not read a part of the channel list's groups");
            }
            return default;
        }
    }
}
