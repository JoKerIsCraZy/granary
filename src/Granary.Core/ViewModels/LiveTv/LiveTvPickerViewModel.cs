using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>One line of the picker: every channel, a collection, a group, or a heading over either.</summary>
/// <param name="CountText">How many of the profile's channels it holds; empty for every channel and for a heading.</param>
/// <param name="Label">Its name and its count in words, for a screen reader.</param>
public sealed record LiveTvPickerEntry(string Name, string CountText, string Label, bool IsHeading, bool IsChosen, string? CollectionId = null,
    string? Group = null)
{
    public bool IsChoice => !IsHeading;
}

/// <summary>
/// The one control for the collections and the groups (the web's <c>GroupsDialog.tsx</c> and <c>GroupPicker.tsx</c>): every
/// channel first, then the collections, then the groups, narrowed by what is typed. A lineup can have thousands of groups.
/// </summary>
public sealed partial class LiveTvPickerViewModel : ObservableObject
{
    private readonly IReadOnlyList<TvCollection> _collections;
    private readonly IReadOnlyList<TvGroup> _groups;
    private readonly string? _collection;
    private readonly string? _group;
    private readonly Action<LiveTvPickerEntry> _choose;
    private readonly bool _isOfGroups;

    /// <param name="isOfGroups">Only the groups are to pick from, as in the player's channel list: the words are of groups alone.</param>
    internal LiveTvPickerViewModel(IReadOnlyList<TvCollection> collections, IReadOnlyList<TvGroup> groups, string? collection, string? group,
        Action<LiveTvPickerEntry> choose, bool isOfGroups = false)
    {
        _isOfGroups = isOfGroups;
        _collections = collections;
        _groups = groups;
        _collection = collection;
        _group = group;
        _choose = choose;
        Entries = Matching();
    }

    // With no group in the lineup, the words are of collections alone.
    private bool HasGroups => _groups.Count > 0;

    public string Title => AppText.Get(_isOfGroups ? "web.tv.groups.title" : HasGroups ? "web.tv.picker.title" : "web.tv.picker.collections");

    /// <summary>"Find a collection or group", in the box.</summary>
    public string FindText => AppText.Get(_isOfGroups ? "web.tv.groups.find" : HasGroups ? "web.tv.picker.find" : "web.tv.picker.findCollection");

    /// <summary>"No collection or group has that name".</summary>
    public string NoneText => AppText.Get(_isOfGroups ? "web.tv.groups.none" : HasGroups ? "web.tv.picker.none" : "web.tv.picker.noCollection");

    [ObservableProperty]
    public partial string Typed { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoMatch), nameof(First))]
    public partial IReadOnlyList<LiveTvPickerEntry> Entries { get; private set; }

    /// <summary>Only "All channels" is left of what was typed.</summary>
    public bool HasNoMatch => Entries.Count == 1 && Typed.Trim().Length > 0;

    /// <summary>
    /// The entry Enter picks from the box: the one in use, or the first match once typing starts. None when nothing has the
    /// name: a slip of the hand must not pick every channel.
    /// </summary>
    public LiveTvPickerEntry? First => HasNoMatch ? null
        : Typed.Trim().Length > 0 ? Entries.Skip(1).FirstOrDefault(entry => entry.IsChoice) : Entries.FirstOrDefault(entry => entry.IsChosen) ?? Entries[0];

    /// <summary>Narrows the page to the entry; false for a heading, which is no choice.</summary>
    public bool Choose(LiveTvPickerEntry? entry)
    {
        if (entry is not { IsChoice: true })
        {
            return false;
        }
        _choose(entry);
        return true;
    }

    partial void OnTypedChanged(string value) => Entries = Matching();

    private List<LiveTvPickerEntry> Matching()
    {
        var collections = TvGroups.Matching(_collections, Typed, collection => collection.Name);
        var groups = TvGroups.Matching(_groups, Typed, group => group.Name);
        // Each kind under its heading when both are listed.
        bool headed = collections.Count > 0 && groups.Count > 0;
        string all = AppText.Get(_isOfGroups ? "web.tv.groups.all" : "web.tv.picker.all");
        var entries = new List<LiveTvPickerEntry> { new(all, "", all, IsHeading: false, IsChosen: _collection is null && _group is null) };
        if (headed)
        {
            entries.Add(Heading("web.tv.picker.collections"));
        }
        entries.AddRange(collections.Select(collection => Entry(collection.Name, collection.ChannelCount, collection.Id == _collection, collection.Id, null)));
        if (headed)
        {
            entries.Add(Heading("web.tv.groups.title"));
        }
        entries.AddRange(groups.Select(group => Entry(group.Name, group.ChannelCount, _collection is null && TvGroups.IsSame(group.Name, _group), null, group.Name)));
        return entries;
    }

    private static LiveTvPickerEntry Heading(string key) => new(AppText.Get(key), "", AppText.Get(key), IsHeading: true, IsChosen: false);

    private static LiveTvPickerEntry Entry(string name, int count, bool isChosen, string? collection, string? group) =>
        new(name, AppText.Number(count), $"{name}, {AppText.Get("web.tv.guide.channelCount", ("count", count))}", IsHeading: false, isChosen, collection, group);
}
