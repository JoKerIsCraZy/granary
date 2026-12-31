using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>
/// One channel of On Now with what it shows, as a card, a row or a card of a shelf. It keeps its place while its list is read
/// again, and takes the new answer in place, so nothing on screen jumps.
/// </summary>
public sealed partial class OnNowCardViewModel : ObservableObject
{
    private readonly IOnNowHost _host;

    internal OnNowCardViewModel(TvOnNowItem item, IOnNowHost host)
    {
        _host = host;
        Item = item;
        Channel = TvChannelLook.Of(item.Channel, host.Server);
        Artwork = TvArtworkLook.Of(Channel, item.Now, host.Server);
        IsFavorite = item.Channel.Favorite;
        Text = OnNowText.Of(item, host.Now, host.Zone);
    }

    /// <summary>What the server said last.</summary>
    public TvOnNowItem Item { get; private set; }

    [ObservableProperty]
    public partial TvChannelLook Channel { get; private set; }

    [ObservableProperty]
    public partial TvArtworkLook Artwork { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DetailsLabel), nameof(OffersDetails), nameof(Label), nameof(Position), nameof(WatchHint), nameof(IsWaiting), nameof(ShowsPlay))]
    public partial OnNowText Text { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FavoriteLabel))]
    public partial bool IsFavorite { get; internal set; }

    /// <summary>What the star does: "Add 12 Daily News to favorites".</summary>
    public string FavoriteLabel =>
        AppText.Get(IsFavorite ? "web.tv.channel.removeFavorite" : "web.tv.channel.addFavorite", ("channel", Channel.Label));

    /// <summary>"Watch 12 Daily News", and that this PC cannot play it, where that is known.</summary>
    public string WatchLabel => AppText.Get("web.tv.channel.watch", ("channel", Channel.Label))
        + (Channel.IsUnplayable ? TvText.Separator + AppText.Get("web.tv.live.unplayable") : "");

    /// <summary>What pointing at the picture says: a scheduled channel with nothing on starts by itself.</summary>
    public string WatchHint => IsWaiting ? AppText.Get("web.tv.player.nothingPlaying.body") : WatchLabel;

    /// <summary>A scheduled channel with nothing on now.</summary>
    public bool IsWaiting => !Text.Plays && Item is { Reason: "no_program", Channel.IsLive: false };

    /// <summary>The picture shows a play mark: watching shows a program at once.</summary>
    public bool ShowsPlay => Text.Plays && !Channel.IsUnplayable;

    /// <summary>"Details of The Glass Horizon (2024)".</summary>
    public string DetailsLabel => AppText.Get("web.tv.onNow.detailsOf", ("title", Text.Heading));

    /// <summary>The whole card for a screen reader: the channel, what is on, and how long it has left.</summary>
    public string Label => string.Join(TvText.Separator, new[]
    {
        Channel.Label, Text.Heading, Text.SecondLine, Channel.IsUnplayable ? AppText.Get("web.tv.live.unplayable") : "", Text.TimeLeft,
    }.Where(part => part.Length > 0));

    /// <summary>How far the program is, 0 to 1.</summary>
    public double Position => Text.Percent / 100.0;

    /// <summary>Takes a newer answer for the same channel.</summary>
    internal void Update(TvOnNowItem item)
    {
        Item = item;
        Channel = TvChannelLook.Of(item.Channel, _host.Server);
        Artwork = TvArtworkLook.Of(Channel, item.Now, _host.Server);
        if (!_host.IsSavingFavorite(item.Channel.Id))
        {
            IsFavorite = item.Channel.Favorite;
        }
        Tick();
    }

    /// <summary>What is on has details to open; Home's cards leave them to Live TV's page.</summary>
    public bool OffersDetails => Text.HasProgram && _host.HasDetails;

    /// <summary>Counts on: the time left and the bar as of now.</summary>
    internal void Tick() => Text = OnNowText.Of(Item, _host.Now, _host.Zone);

    [RelayCommand]
    private Task ToggleFavoriteAsync() => _host.SetFavoriteAsync(Item.Channel.Id, !IsFavorite);

    /// <summary>Watches the channel.</summary>
    [RelayCommand]
    private Task WatchAsync() => _host.WatchAsync(Item.Channel.Id);

    /// <summary>Opens the details of what is on; a channel that shows nothing with a name has none.</summary>
    [RelayCommand]
    private void ShowDetails()
    {
        if (OffersDetails)
        {
            _host.ShowDetails(this);
        }
    }

    /// <summary>Goes to the later program a search found the channel by.</summary>
    [RelayCommand]
    private void ShowMatch()
    {
        if (Text.MatchStart is { } start)
        {
            _host.ShowInGuide(Item.Channel.Id, start);
        }
    }

    partial void OnChannelChanged(TvChannelLook value)
    {
        OnPropertyChanged(nameof(FavoriteLabel));
        OnPropertyChanged(nameof(Label));
        OnPropertyChanged(nameof(WatchLabel));
        OnPropertyChanged(nameof(WatchHint));
        OnPropertyChanged(nameof(ShowsPlay));
    }
}

/// <summary>What the cards of a page share: its server, its clock and zone, and what a card's buttons do.</summary>
internal interface IOnNowHost
{
    Uri Server { get; }

    DateTimeOffset Now { get; }

    TvZone Zone { get; }

    /// <summary>The profile's channels as the last answer named them; a page read under another is out of date.</summary>
    string? LineupRevision { get; }

    /// <summary>An instant of the server's clock on this PC's.</summary>
    DateTimeOffset ToLocal(DateTimeOffset serverTime);

    /// <summary>The viewer's own mark is on its way: an answer from before it does not turn the star back.</summary>
    bool IsSavingFavorite(string channelId);

    Task SetFavoriteAsync(string channelId, bool favorite);

    /// <summary>The page shows a program's details.</summary>
    bool HasDetails { get; }

    void ShowDetails(OnNowCardViewModel card);

    /// <summary>Opens the guide at a program of a channel.</summary>
    void ShowInGuide(string channelId, DateTimeOffset at);

    /// <summary>Opens a channel in the player.</summary>
    Task WatchAsync(string channelId);

    /// <summary>Reads what the channels of a list show now, and notes the server's clock.</summary>
    Task<TvOnNowPage> ReadAsync(TvFilter filter, int offset, int limit, CancellationToken cancellationToken);

    /// <summary>As <see cref="ReadAsync"/>, for one channel with the programs that follow.</summary>
    /// <param name="isWide">Its picture is drawn wider than a card's.</param>
    Task<TvOnNowPage> ReadChannelAsync(string channelId, bool isWide, CancellationToken cancellationToken);
}
