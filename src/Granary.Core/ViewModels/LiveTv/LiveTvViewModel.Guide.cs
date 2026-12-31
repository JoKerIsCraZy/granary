using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Images;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Guide;
using Granary.Core.ViewModels.LiveTv.Guide;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>The page's two views, the Full Guide and On Now, and where the guide reads from.</summary>
public sealed partial class LiveTvViewModel : IGuideSource
{
    // The details' picture is as wide as they are, at 200 %, or the poster that stands in for it whole.
    private static readonly ImageSizes GuideSizes = new(Poster: 240, Backdrop: 780, Logo: 300);

    // The guide was asked for, at a program or as it is, until it takes that.
    private (string? ChannelId, DateTimeOffset At, bool AmongAll)? _askedFor;

    // What a row on Home asked for, until the page takes it: these channels, as On Now.
    private LiveTvOnNowRouteParameter? _askedChannels;

    /// <summary>The guide until the profile chose On Now; the choice is kept for the next visit.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFullGuide), nameof(IsOnNow))]
    public partial LiveTvView View { get; private set; }

    public bool IsFullGuide => View == LiveTvView.FullGuide;

    public bool IsOnNow => View == LiveTvView.OnNow;

    /// <summary>The channels' schedules on a time grid; null in the other view.</summary>
    [ObservableProperty]
    public partial GuideViewModel? Guide { get; private set; }

    string? IGuideSource.LineupRevision => _revision;

    /// <summary>Opens the guide from the player. A program its list of channels found is among all of them, whatever the page is narrowed to.</summary>
    public void OpenGuide(LiveTvGuideRouteParameter guide)
    {
        ArgumentNullException.ThrowIfNull(guide);
        OpenGuideAt(guide.ChannelId, guide.At, amongAll: guide.ChannelId is not null);
    }

    /// <summary>Opens On Now on the channels of a row on Home, whatever the profile left the page at.</summary>
    public void OpenOnNow(LiveTvOnNowRouteParameter channels)
    {
        ArgumentNullException.ThrowIfNull(channels);
        (_askedFor, _askedChannels) = (null, channels);
        if (_shownFor == Key())
        {
            CloseDetails();
            TakeAskedFor();
            Arrange();
        }
    }

    void IOnNowHost.ShowInGuide(string channelId, DateTimeOffset at) => OpenGuideAt(channelId, at);

    /// <summary>Opens the guide at a program. The way back from it is the list the page is narrowed to, not a search.</summary>
    /// <param name="amongAll">The program was found among all channels, whatever the page is narrowed to.</param>
    internal void OpenGuideAt(string? channelId, DateTimeOffset at, bool amongAll = false)
    {
        (_askedFor, _askedChannels) = ((channelId, at, amongAll), null);
        if (_shownFor == Key())
        {
            CloseDetails();
            TakeAskedFor();
            Arrange();
        }
    }

    [RelayCommand]
    private void SetView(LiveTvView view)
    {
        if (View != view)
        {
            CloseDetails();
            View = view;
            _choices.Remember(choice => choice with { View = view });
            FollowLastChannel();
            ShowContinue();
            Arrange();
        }
    }

    async Task<TvGuidePage> IGuideSource.ReadGuideAsync(TvFilter filter, GuideSpan span, int offset, string? cursor, int limit, CancellationToken cancellationToken)
    {
        var (asked, saved) = (_lineupStamp, _stars.Count);
        var server = _server!;
        var images = await _images.GetAsync(server, GuideSizes, cancellationToken);
        var page = await WatchedAsync(_api.ListGuideAsync(server.BaseUri, filter, span.From, span.To, offset, cursor, limit, images, cancellationToken));
        NoteAnswer(server, page.ServerTime, page.LineupRevision, asked);
        return page with { Items = [.. page.Items.Select(row => row with { Channel = _stars.On(row.Channel, saved) })] };
    }

    async Task<TvListPosition?> IGuideSource.FindRowAsync(TvFilter filter, string channelId, CancellationToken cancellationToken)
    {
        int asked = _lineupStamp;
        var server = _server!;
        try
        {
            // The place of the one channel asked for: the page around it starts with it.
            var page = await WatchedAsync(_api.ListChannelsAroundAsync(server.BaseUri, filter, channelId, 1, cancellationToken));
            NoteRevision(page.LineupRevision, asked);
            return page.Items is [{ } found, ..] && found.Id == channelId ? page.Position : null;
        }
        catch (SiloApiException ex) when (ex.Status == 404)
        {
            // The list has not got it.
            return null;
        }
    }

    private void ArrangeGuide()
    {
        if (Guide is null)
        {
            var guide = new GuideViewModel(this, this, new GuideParts(_api, _choices, _last, _navigation, _dispatcher, _time, _logger));
            guide.StateChanged += OnGuideStateChanged;
            Guide = guide;
        }
        if (_askedFor is { } program)
        {
            _askedFor = null;
            if (program.ChannelId is { } channelId)
            {
                Guide.OpenAt(channelId, program.At);
            }
        }
        Guide.Show(ListFilter);
        Guide.SetActive(true);
        ShowGuideState();
    }

    // Not a choice to keep: the view and the filters of the next visit are what the viewer picked.
    private void TakeAskedFor()
    {
        if (_askedFor is null && _askedChannels is null)
        {
            return;
        }
        bool wasRestoring = _restoring;
        _restoring = true;
        if (_askedChannels is not null || _askedFor?.ChannelId is not null)
        {
            _searching?.Cancel();
            (Search, _searched, _searching) = ("", "", null);
        }
        if (_askedChannels is { } channels)
        {
            _askedChannels = null;
            (Kind, CollectionId, Group, FavoritesOnly) = (null, channels.CollectionId, channels.Group, channels.FavoritesOnly);
            View = LiveTvView.OnNow;
        }
        else
        {
            if (_askedFor?.AmongAll == true)
            {
                (Kind, CollectionId, Group, FavoritesOnly) = (null, null, null, false);
            }
            View = LiveTvView.FullGuide;
        }
        _restoring = wasRestoring;
        FollowLastChannel();
        ShowContinue();
    }

    private void CloseGuide()
    {
        if (Guide is { } guide)
        {
            guide.StateChanged -= OnGuideStateChanged;
            Guide = null;
            guide.Dispose();
        }
    }

    private void OnGuideStateChanged(object? sender, EventArgs e) => ShowGuideState();

    // The page stands as the guide does.
    private void ShowGuideState()
    {
        if (Guide is not { } guide || !IsFullGuide)
        {
            return;
        }
        IsSearchPartial = guide.IsSearchPartial;
        IsSearchRefused = guide.IsSearchRefused;
        if (guide.State == LibraryLoadState.Error)
        {
            Message = guide.Error;
        }
        else if (guide.State == LibraryLoadState.Empty)
        {
            DescribeEmpty();
        }
        State = guide.State;
    }
}
