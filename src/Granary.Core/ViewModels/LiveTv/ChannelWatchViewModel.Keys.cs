using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.Playback;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.LiveTv;

// Channel up and down, and the star.
public sealed partial class ChannelWatchViewModel
{
    /// <summary>A channel stayed on this long is the last one watched.</summary>
    internal static readonly TimeSpan DwellTime = TimeSpan.FromSeconds(5);

    /// <summary>The keys count from a refused channel until they rested this long.</summary>
    internal static readonly TimeSpan KeysRest = TimeSpan.FromSeconds(60);

    // Presses the channels beside are not known for yet: none is lost, and each goes on from the last.
    private readonly Queue<bool> _steps = new();

    // What the viewer set in this player: a channel read before says it otherwise.
    private readonly Dictionary<string, bool> _favorites = new(StringComparer.Ordinal);

    // A step that was refused: back on the channel it was made from, the keys count from the refused one, or dead channels
    // would be the end of the lineup.
    private (string From, string To)? _refusedStep;
    private Arrival _arrival;
    private string? _remembered;
    private bool _savesFavorite;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(FavoriteLabel))]
    public partial bool IsFavorite { get; private set; }

    /// <summary>What the star does: "Add 12 Daily News to favorites".</summary>
    public string FavoriteLabel => AppText.Get(IsFavorite ? "web.tv.channel.removeFavorite" : "web.tv.channel.addFavorite", ("channel", ChannelName));

    /// <summary>The channel's own details are known, and with them whether it is a favorite.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ToggleFavoriteCommand))]
    public partial bool HasFavorite { get; private set; }

    /// <summary>The profile's lineup has another channel to go to.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ChannelUpCommand))]
    public partial bool CanGoUp { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ChannelDownCommand))]
    public partial bool CanGoDown { get; private set; }

    private TvChannel? UpChannel => Beside(isUp: true);

    private TvChannel? DownChannel => Beside(isUp: false);

    [RelayCommand(CanExecute = nameof(CanGoUp))]
    private void ChannelUp() => Step(isUp: true);

    [RelayCommand(CanExecute = nameof(CanGoDown))]
    private void ChannelDown() => Step(isUp: false);

    /// <summary>A press of a channel key. One that is held goes as fast as the channels can be found, and ends as it is let go.</summary>
    public void Step(bool isUp, bool isHeld = false)
    {
        if (ChannelId.Length == 0 || (isHeld && _steps.Count > 0))
        {
            return;
        }
        _steps.Enqueue(isUp);
        TakeSteps();
    }

    private void TakeSteps()
    {
        while (_steps.TryPeek(out bool isUp))
        {
            if (Beside(isUp) is not { } channel)
            {
                if (!_lineup!.IsReading)
                {
                    _steps.Clear();
                }
                return;
            }
            _steps.Dequeue();
            GoTo(channel.Id, Arrival.Stepped);
        }
    }

    // The channel playing is passed over too: a key always goes somewhere else.
    private TvChannel? Beside(bool isUp)
    {
        if (_lineup is not { } lineup || ChannelId.Length == 0)
        {
            return null;
        }
        if (_refusedStep is { } step && step.From == ChannelId && From(step.To) is { } channel && channel.Id != ChannelId)
        {
            return channel;
        }
        return From(ChannelId);

        TvChannel? From(string id) => isUp ? lineup.UpFrom(id) : lineup.DownFrom(id);
    }

    private void OnLineupChanged(object? sender, EventArgs e)
    {
        if (_isClosed || ChannelId.Length == 0)
        {
            return;
        }
        Channel = Known(ChannelId) ?? Channel;
        if (FallBack())
        {
            return;
        }
        TakeSteps();
        Refresh();
    }

    // As the lineup has the channel, else as it was read with what it plays.
    private TvChannel? Known(string channelId)
    {
        var channel = _lineup?.Find(channelId) ?? (_onNow is { } item && item.Channel.Id == channelId ? item.Channel : null);
        return channel is not null && _favorites.TryGetValue(channelId, out bool favorite) ? channel with { Favorite = favorite } : channel;
    }

    private void KeepRefusedStep(string from, string to)
    {
        _refusedStep = (from, to);
        _keysRest.Set(KeysRest, () =>
        {
            ForgetRefusedStep();
            Refresh();
        });
    }

    private void ForgetRefusedStep()
    {
        _keysRest.Clear();
        if (_refusedStep is not null)
        {
            _refusedStep = null;
            _lineup?.From(ChannelId);
        }
    }

    [RelayCommand(CanExecute = nameof(HasFavorite))]
    private async Task ToggleFavoriteAsync()
    {
        if (Channel is not { } channel || _savesFavorite)
        {
            return;
        }
        bool favorite = !IsFavorite;
        _savesFavorite = true;
        Star(channel.Id, favorite);
        try
        {
            await _api.SetFavoriteAsync(_server, channel.Id, favorite, _profileId, CancellationToken.None);
            _changes.NoteOwn();
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex) || ex is Api.ProfileChangedException)
        {
            _logger.LogWarning(ex, "Could not save a favorite channel");
            Star(channel.Id, !favorite);
            if (!_isClosed)
            {
                _player?.Say(new PlaybackNotice(AppText.Get("web.tv.favorite.saveFailed"), "", IsWarning: true));
            }
        }
        finally
        {
            _savesFavorite = false;
        }
    }

    private void Star(string channelId, bool favorite)
    {
        _favorites[channelId] = favorite;
        if (Channel is { } shown && shown.Id == channelId)
        {
            Channel = shown with { Favorite = favorite };
        }
    }
}
