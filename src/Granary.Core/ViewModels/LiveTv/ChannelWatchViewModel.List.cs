using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Abstractions;

namespace Granary.Core.ViewModels.LiveTv;

// The channel list beside the picture, while it is open.
public sealed partial class ChannelWatchViewModel
{
    /// <summary>The list of channels to pick from; null while it is closed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsListOpen))]
    public partial ChannelTrayViewModel? List { get; private set; }

    public bool IsListOpen => List is not null;

    /// <summary>The profile's lineup has channels to list.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenListCommand), nameof(OpenGuideCommand))]
    public partial bool HasChannels { get; private set; }

    /// <summary>A digit typed while watching opens the list on that number, as a remote does; false when there is no list to open.</summary>
    public bool OpenListAt(char digit)
    {
        if (!char.IsAsciiDigit(digit) || !HasChannels || IsListOpen)
        {
            return false;
        }
        ShowList(digit.ToString());
        return true;
    }

    /// <summary>Closes the list; false when it is not open.</summary>
    public bool CloseList()
    {
        if (List is not { } list)
        {
            return false;
        }
        List = null;
        list.Dispose();
        return true;
    }

    [RelayCommand(CanExecute = nameof(HasChannels))]
    private void OpenList()
    {
        if (!IsListOpen)
        {
            ShowList("");
        }
    }

    private void ShowList(string digit)
    {
        if (_isClosed || ChannelId.Length == 0)
        {
            return;
        }
        List = new ChannelTrayViewModel(new ChannelTrayParts(_api, _server, _clock, _timeZone, _changes, _choices, _dispatcher, _time, _logger),
            ChannelId, Channel, digit, picked =>
            {
                CloseList();
                if (picked is not null)
                {
                    GoTo(picked, Arrival.Picked);
                }
            }, ShowGuide);
    }

    /// <summary>The whole schedule, with the player as the bar under it.</summary>
    [RelayCommand(CanExecute = nameof(HasChannels))]
    private void OpenGuide() => ShowGuide(new LiveTvGuideRouteParameter());

    private void ShowGuide(LiveTvGuideRouteParameter guide)
    {
        CloseList();
        _player?.ShowGuide(guide);
    }
}
