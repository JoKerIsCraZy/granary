using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api.LiveTv;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.LiveTv;

public enum ChannelGroupKind
{
    All,
    Favorites,

    /// <summary>An administrator's set of channels.</summary>
    Collection,

    /// <summary>A source's own group of its channels.</summary>
    Source,
}

/// <summary>What the player's channel list is narrowed to, as one of the entries beside it.</summary>
public sealed partial class ChannelGroupViewModel : ObservableObject
{
    internal ChannelGroupViewModel(ChannelGroupKind kind, string id, string name)
    {
        Kind = kind;
        Id = id;
        Name = name;
    }

    public ChannelGroupKind Kind { get; }

    /// <summary>The collection's id, or the source group's name; empty for all and the favorites.</summary>
    internal string Id { get; }

    /// <summary>A collection can be renamed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Label))]
    public partial string Name { get; internal set; }

    /// <summary>How many channels it holds; null until the server said.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CountText), nameof(Label))]
    public partial int? Count { get; internal set; }

    public string CountText => Count is { } count ? AppText.Number(count) : "";

    /// <summary>Its name and its count in words, for a screen reader.</summary>
    public string Label => Count is { } count ? $"{Name}, {AppText.Get("web.tv.guide.channelCount", ("count", count))}" : Name;

    /// <summary>The one Tab stops at: the group chosen, also while a search looks in all channels.</summary>
    [ObservableProperty]
    public partial bool IsActive { get; internal set; }

    /// <summary>The list shows its channels: not while a search looks in all of them.</summary>
    [ObservableProperty]
    public partial bool IsChosen { get; internal set; }

    public bool IsFavorites => Kind == ChannelGroupKind.Favorites;

    internal TvFilter Filter => Kind switch
    {
        ChannelGroupKind.Favorites => new TvFilter(FavoritesOnly: true),
        ChannelGroupKind.Collection => new TvFilter(CollectionId: Id),
        ChannelGroupKind.Source => new TvFilter(Group: Id),
        _ => TvFilter.All,
    };
}
