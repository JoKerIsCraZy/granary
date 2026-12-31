using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Abstractions;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>
/// More about one program: its picture, when and where it is on, what it is, and what follows it on the channel (the web's
/// <c>components/tv/ProgramPanel.tsx</c>). It opens with what the page holds; a program the library has no overview for is read by
/// itself, for its guide's description and who is in it.
/// </summary>
public abstract partial class ProgramPanelViewModel : ObservableObject
{
    private readonly LiveTvApi _api;
    private readonly INavigationService _navigation;
    // The programs' own reads, by their ids: what one says does not change while the details are open.
    private readonly Dictionary<string, TvProgram> _own = new(StringComparer.Ordinal);
    private readonly HashSet<string> _asked = new(StringComparer.Ordinal);
    private TvPanel _panel;

    /// <param name="isFavorite">As the page shows it: a star just turned may still be on its way to the server.</param>
    private protected ProgramPanelViewModel(TvPanel panel, bool isFavorite, IOnNowHost host, LiveTvApi api, INavigationService navigation, ILogger logger)
    {
        Host = host;
        _api = api;
        _navigation = navigation;
        Logger = logger;
        _panel = panel;
        Channel = TvChannelLook.Of(panel.Channel, host.Server);
        Artwork = TvArtworkLook.Of(Channel, panel.Slot, host.Server);
        IsFavorite = isFavorite;
        Text = ProgramDetailsText.Of(panel, host.Now, host.Zone);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WatchLabel), nameof(FavoriteLabel))]
    public partial TvChannelLook Channel { get; private set; }

    [ObservableProperty]
    public partial TvArtworkLook Artwork { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WatchText), nameof(DetailsLabel))]
    public partial ProgramDetailsText Text { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<TvFact> Facts { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUpNext))]
    public partial IReadOnlyList<TvUpNext> UpNext { get; private set; } = [];

    /// <summary>What it is about: the library's overview, else the guide's description; without a program, what there is to say.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAbout))]
    public partial string About { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCredits))]
    public partial IReadOnlyList<TvCreditLine> Credits { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FavoriteLabel))]
    public partial bool IsFavorite { get; private protected set; }

    /// <summary>The library's title behind the program; null when there is none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsInLibrary))]
    public partial string? LibraryItem { get; private set; }

    public bool IsInLibrary => LibraryItem is not null;

    public bool HasUpNext => UpNext.Count > 0;

    public bool HasAbout => About.Length > 0;

    public bool HasCredits => Credits.Count > 0;

    /// <summary>"Watch"; "Watch what's on now" for a program that is not on, whose channel can be watched all the same; "Watch channel" without one.</summary>
    public string WatchText => AppText.Get(Text.IsOn ? "web.tv.detail.watch" : Text.IsScheduled ? "web.tv.detail.watchNow" : "web.tv.detail.watchChannel");

    /// <summary>"Watch 12 Daily News".</summary>
    public string WatchLabel => AppText.Get("web.tv.channel.watch", ("channel", Channel.Label));

    public string FavoriteLabel =>
        AppText.Get(IsFavorite ? "web.tv.channel.removeFavorite" : "web.tv.channel.addFavorite", ("channel", Channel.Label));

    /// <summary>"Details of The Glass Horizon (2024)".</summary>
    public string DetailsLabel => AppText.Get("web.tv.onNow.detailsOf", ("title", Text.Heading));

    private protected IOnNowHost Host { get; }

    private protected ILogger Logger { get; }

    private protected TvPanel Panel => _panel;

    internal void TurnFavorite(string channelId, bool favorite)
    {
        if (channelId == _panel.Channel.Id)
        {
            IsFavorite = favorite;
        }
    }

    [RelayCommand]
    private Task ToggleFavoriteAsync() => Host.SetFavoriteAsync(_panel.Channel.Id, !IsFavorite);

    [RelayCommand]
    private Task WatchAsync() => Host.WatchAsync(_panel.Channel.Id);

    [RelayCommand]
    private void OpenInLibrary()
    {
        if (LibraryItem is { } item)
        {
            _navigation.NavigateTo(AppRoute.Item, item);
        }
    }

    /// <summary>Draws the details from <paramref name="panel"/>, as of now.</summary>
    private protected void Draw(TvPanel panel)
    {
        _panel = panel;
        Channel = TvChannelLook.Of(panel.Channel, Host.Server);
        Text = ProgramDetailsText.Of(panel, Host.Now, Host.Zone);
        Artwork = TvArtworkLook.Of(Channel, panel.Slot, Host.Server);
        var facts = panel.Slot is { } slot ? ProgramDetailsText.FactsOf(slot, Text.IsOn) : [];
        if (!facts.SequenceEqual(Facts))
        {
            Facts = facts;
        }
        var upcoming = ProgramDetailsText.UpNextOf(panel.UpNext, Host.Zone);
        if (!upcoming.SequenceEqual(UpNext))
        {
            UpNext = upcoming;
        }
        LibraryItem = string.IsNullOrEmpty(panel.Slot?.Program.MediaItemId) ? null : panel.Slot.Program.MediaItemId;
        DrawAbout();
    }

    /// <summary>A program without an overview is to be read by itself: at once, unless the details wait for the viewer to rest on it.</summary>
    private protected virtual void AskFor(string programId) => _ = ReadOwnAsync(programId);

    // One that is gone, or cannot be read, leaves the details without a description.
    private protected async Task ReadOwnAsync(string programId)
    {
        if (_panel.Slot?.Program.Id != programId || !_asked.Add(programId))
        {
            return;
        }
        try
        {
            _own[programId] = await _api.GetProgramAsync(Host.Server, programId, CancellationToken.None);
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex))
        {
            Logger.LogInformation(ex, "Could not read a program of Live TV");
            return;
        }
        if (_panel.Slot?.Program.Id == programId)
        {
            DrawAbout();
        }
    }

    private void DrawAbout()
    {
        if (_panel.Slot is not { } slot)
        {
            About = Text.Note;
            Credits = [];
            return;
        }
        string id = slot.Program.Id;
        string overview = TvText.Overview(slot.Summary?.Overview);
        var own = _own.GetValueOrDefault(id);
        About = overview.Length > 0 ? overview : (own?.Description ?? "").Trim();
        var credits = ProgramDetailsText.CreditsOf(own?.Credits);
        if (!credits.SequenceEqual(Credits))
        {
            Credits = credits;
        }
        if (overview.Length == 0 && own is null && !_asked.Contains(id))
        {
            AskFor(id);
        }
    }
}
