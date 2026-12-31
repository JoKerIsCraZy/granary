using Granary.App.Controls.LiveTv;
using Granary.Core.Playback;
using Granary.Core.ViewModels.LiveTv;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;

namespace Granary.App.Views;

// The list of channels beside the picture, as the web's ChannelTray in pages/tv/TVWatch.tsx: the picture gets smaller and plays
// on, its controls stay up but take no clicks, and a click on it, Back or a channel picked closes the list. Meanwhile the
// keys and a game controller are the list's (ChannelTray.Keys.cs).
public sealed partial class PlayerPage
{
    private ChannelTray? _channelTray;

    // What had the focus as the list opened, and gets it back.
    private Control? _listOpener;

    // The page less the list.
    private double PictureHeight => Math.Max(0, ActualHeight - ListRow.Height.Value);

    private FocusState KeyFocus => _lastInputWasKey ? FocusState.Keyboard : FocusState.Programmatic;

    private void ShowChannelList()
    {
        var list = ViewModel.Channel?.List;
        if (_channelTray?.ViewModel == list)
        {
            return;
        }
        if (_channelTray is { } closed)
        {
            _channelTray = null;
            closed.Close();
        }
        if (list is not null)
        {
            CloseMenus();
            _listOpener ??= XamlRoot is { } root ? FocusManager.GetFocusedElement(root) as Control : null;
            _channelTray = new ChannelTray(list, () => KeyFocus);
        }
        ShowControls();
        ArrangeHud();
        if (_channelTray is null)
        {
            LeaveChannelList();
        }
        // Only now: the focus is out of the list already, so WinUI hands it to nothing else.
        ListHost.Child = _channelTray;
        ListHost.Visibility = _channelTray is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void LeaveChannelList()
    {
        var opener = _listOpener;
        _listOpener = null;
        if (opener is null || ReferenceEquals(opener, this) || !IsWithin(opener, this) || !IsShown(opener) || !opener.Focus(KeyFocus))
        {
            Focus(FocusState.Programmatic);
        }
    }

    /// <summary>One step back out of the channel list: its picker of groups closes first, then the list. False when it is not open.</summary>
    public bool GoBackInChannelList()
    {
        if (_channelTray is not { } tray)
        {
            return false;
        }
        tray.GoBack();
        return true;
    }

    /// <summary>Closes the channel list beside the picture; false when it is not open.</summary>
    public bool CloseChannelList() => ViewModel.Channel?.CloseList() == true;

    /// <summary>Gives the list its place on a page of this size, and hands back what is left for the picture.</summary>
    private Size PlaceChannelList(Size page)
    {
        if (_channelTray is not { } tray || page.Width <= 0 || page.Height <= 0)
        {
            ListColumn.Width = ListRow.Height = new GridLength(0);
            return page;
        }
        var place = ChannelListPlace.For(page.Width, page.Height);
        ListColumn.Width = new GridLength(place.IsSheet ? 0 : place.Width);
        ListRow.Height = new GridLength(place.IsSheet ? place.Height : 0);
        Grid.SetRow(ListHost, place.IsSheet ? 1 : 0);
        Grid.SetColumn(ListHost, place.IsSheet ? 0 : 1);
        Grid.SetColumnSpan(ListHost, place.IsSheet ? 2 : 1);
        // Beside the picture its first line stands below the title bar's strip and Exit full screen.
        tray.Arrange(place.Width, page.Width, page.Height, place.IsSheet, top: place.IsSheet ? 12 : TitleBarHeight + 4);
        return place.IsSheet ? new Size(page.Width, page.Height - place.Height) : new Size(page.Width - place.Width, page.Height);
    }
}
