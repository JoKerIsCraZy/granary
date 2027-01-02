using Granary.App.Views;
using Granary.Core.Abstractions;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;

namespace Granary.App.Services;

/// <summary>
/// Maps <see cref="AppRoute"/> to pages in the main window's frame and keeps its back stack. The player is not a page: its
/// route goes to the <see cref="IPlayerOverlay"/> over the window, and while that fills the window, Back closes it and any
/// other page closes it first, as leaving the player always ended playback.
/// </summary>
public sealed class NavigationService : INavigationService
{
    private static readonly Dictionary<AppRoute, Type> Pages = new()
    {
        [AppRoute.Home] = typeof(HomeStop),
        [AppRoute.Servers] = typeof(ServersPage),
        [AppRoute.AddServer] = typeof(AddServerPage),
        [AppRoute.SignIn] = typeof(SignInPage),
        [AppRoute.ProfilePicker] = typeof(ProfilePickerPage),
        [AppRoute.ChangePassword] = typeof(ChangePasswordPage),
        [AppRoute.Search] = typeof(SearchPage),
        [AppRoute.Library] = typeof(LibraryStop),
        [AppRoute.Item] = typeof(ItemDetailPage),
        [AppRoute.Reader] = typeof(ReaderPage),
        [AppRoute.Section] = typeof(SectionPage),
        [AppRoute.Settings] = typeof(SettingsPage),
        [AppRoute.About] = typeof(AboutPage),
        [AppRoute.List] = typeof(PersonalListPage),
        [AppRoute.Collections] = typeof(CollectionsPage),
        // A collection's titles show as a list does.
        [AppRoute.Collection] = typeof(PersonalListPage),
        [AppRoute.ForYou] = typeof(ForYouPage),
        [AppRoute.RecommendationSection] = typeof(RecommendationSectionPage),
        [AppRoute.Calendar] = typeof(CalendarPage),
        [AppRoute.LiveTv] = typeof(LiveTvPage),
        [AppRoute.Notifications] = typeof(NotificationsPage),
        [AppRoute.Issues] = typeof(IssuesPage),
        [AppRoute.Requests] = typeof(RequestsPage),
        [AppRoute.Title] = typeof(TitlePage),
        [AppRoute.RequestTitles] = typeof(RequestTitlesPage),
        [AppRoute.Admin] = typeof(AdminPage),
        [AppRoute.CollectionEditor] = typeof(CollectionEditorPage),
        [AppRoute.Person] = typeof(PersonPage),
        [AppRoute.WatchParty] = typeof(WatchPartyPage),
        [AppRoute.WatchPartyRoom] = typeof(WatchPartyRoomPage),
        [AppRoute.BoxSet] = typeof(BoxSetPage),
        [AppRoute.Downloads] = typeof(DownloadsPage),
        [AppRoute.DownloadedSeries] = typeof(DownloadedSeriesPage),
        [AppRoute.PluginApp] = typeof(PluginAppPage),
    };

    private static readonly Dictionary<Type, AppRoute> Routes = Pages.Where(p => p.Key != AppRoute.Collection).ToDictionary(p => p.Value, p => p.Key);

    private Frame? _frame;
    private IPlayerOverlay? _player;

    // The page shown changed its parameter in place: its entry in the back stack takes it once another page opens.
    private bool _isParameterReplaced;

    // How many pages lay under the section's own page when it was shown: 0 under Home or a reset, 1 (Home) otherwise.
    private int _sectionDepth;

    public AppRoute? Current { get; private set; }

    public long PlayerStarts { get; private set; }

    /// <summary>The parameter the current page was opened with.</summary>
    public object? CurrentParameter { get; private set; }

    public bool CanGoBack => _player?.IsPlayerFull == true || _frame?.CanGoBack == true;

    /// <summary>
    /// The page is a sidebar section's own page (or the page a reset showed), not one opened within it: Back from a remote
    /// then moves focus to the sidebar first (MainWindow.Remote.cs).
    /// </summary>
    public bool IsAtSection => _frame is null || _frame.BackStack.Count <= _sectionDepth;

    /// <summary>
    /// The page shown came with a reset, a new start (a sign-in, a profile picked), not as a section or from another page:
    /// opened with a key, it starts as a page opened with OK (MainWindow.Remote.cs). Set before the frame's events.
    /// </summary>
    public bool IsStart { get; private set; }

    /// <summary>Raised after every navigation, Back included, and after the history was reset.</summary>
    public event EventHandler<AppRoute>? Navigated;

    /// <summary>
    /// Asked before each navigation with the route it goes to: a transition to play instead of the frame's own, or
    /// null for the frame's own. The window replaces it where the sidebar changes its width with the page.
    /// </summary>
    public Func<AppRoute, NavigationTransitionInfo?>? TransitionFor { get; set; }

    public void Attach(Frame frame) => _frame = frame;

    public void AttachPlayer(IPlayerOverlay player) => _player = player;

    public void NavigateTo(AppRoute route, object? parameter = null)
    {
        if (route == AppRoute.Player)
        {
            PlayerStarts++;
            _player?.Play(parameter);
            return;
        }
        if (Holds(() => NavigateTo(route, parameter)))
        {
            return;
        }
        CloseFullPlayer();
        if (_frame is null || (route == Current && Equals(parameter, CurrentParameter)))
        {
            return;
        }
        Navigate(route, parameter);
        Arrived(route, parameter);
    }

    /// <summary>
    /// A sidebar section (Home, Search, a library), as the apps' tabs: it does not stack on the pages visited before.
    /// Only Home stays under it, so Back from a section goes Home and from Home nowhere; pages opened within a section
    /// stack on it as before. A section picked again goes back to its own page.
    /// </summary>
    public void ShowSection(AppRoute route, object? parameter = null)
    {
        if (Holds(() => ShowSection(route, parameter)))
        {
            return;
        }
        CloseFullPlayer();
        if (_frame is null)
        {
            return;
        }
        if (route != Current || !Equals(parameter, CurrentParameter))
        {
            Navigate(route, parameter);
        }
        var home = _frame.BackStack.FirstOrDefault(e => e.SourcePageType == typeof(HomeStop));
        _frame.BackStack.Clear();
        if (route != AppRoute.Home)
        {
            _frame.BackStack.Add(home ?? new PageStackEntry(typeof(HomeStop), null, null));
        }
        _sectionDepth = _frame.BackStack.Count;
        Arrived(route, parameter);
    }

    /// <summary>A new start (a sign-in, another profile): the player closes too, even as the bar.</summary>
    public void ResetTo(AppRoute route, object? parameter = null)
    {
        if (_player?.IsPlayerOpen == true)
        {
            _player.ClosePlayer();
        }
        if (_frame is null)
        {
            return;
        }
        Navigate(route, parameter, isStart: true);
        _frame.BackStack.Clear();
        _sectionDepth = 0;
        Arrived(route, parameter);
    }

    public void GoBack()
    {
        if (_player?.IsPlayerFull == true)
        {
            LeavePlayer();
            return;
        }
        if (_frame is not { CanGoBack: true } frame || Holds(GoBack))
        {
            return;
        }
        var entry = frame.BackStack[^1];
        AppRoute? route = Routes.TryGetValue(entry.SourcePageType, out var type)
            ? type == AppRoute.List && entry.Parameter is CollectionRouteParameter ? AppRoute.Collection : type
            : null;
        IsStart = false;
        if (route is { } target && TransitionFor?.Invoke(target) is { } transition)
        {
            frame.GoBack(transition);
        }
        else
        {
            frame.GoBack();
        }
        // Back from a section to Home leaves Home its own section: a page opened from it then is one level in.
        _sectionDepth = Math.Min(_sectionDepth, frame.BackStack.Count);
        if (route is { } arrived)
        {
            Arrived(arrived, entry.Parameter);
        }
    }

    public void ReplaceParameter(object? parameter)
    {
        CurrentParameter = parameter;
        _isParameterReplaced = true;
    }

    private void Navigate(AppRoute route, object? parameter, bool isStart = false)
    {
        IsStart = isStart;
        var left = _frame!.CurrentSourcePageType;
        if (TransitionFor?.Invoke(route) is { } transition)
        {
            _frame.Navigate(Pages[route], parameter, transition);
        }
        else
        {
            _frame.Navigate(Pages[route], parameter);
        }
        if (_isParameterReplaced && _frame.BackStack is [.., var entry] && entry.SourcePageType == left)
        {
            _frame.BackStack[^1] = new PageStackEntry(entry.SourcePageType, CurrentParameter, entry.NavigationTransitionInfo);
        }
    }

    public void LeavePlayer()
    {
        if (_player?.IsPlayerOpen == true)
        {
            _player.ClosePlayer();
        }
        // Played from the start (--play): nothing is under the player.
        if (Current is null)
        {
            ResetTo(AppRoute.Home);
        }
    }

    private void CloseFullPlayer()
    {
        if (_player?.IsPlayerFull == true)
        {
            _player.ClosePlayer();
        }
    }

    // A page with something to lose asks first (ILeaveGuard); the navigation goes on once it lets go.
    private bool Holds(Action go)
    {
        if (_frame?.Content is not ILeaveGuard { AsksBeforeLeaving: true } guard)
        {
            return false;
        }
        _ = AskAsync(guard, go);
        return true;
    }

    private async Task AskAsync(ILeaveGuard guard, Action go)
    {
        if (await guard.ConfirmLeaveAsync())
        {
            // A new start (sign-in, another profile) may have replaced the page while it asked: nothing is left to go from.
            if (!ReferenceEquals(_frame?.Content, guard))
            {
                return;
            }
            go();
            if (ReferenceEquals(_frame?.Content, guard))
            {
                guard.Rearm();
            }
        }
        else if (Current is { } current)
        {
            // The page stayed: the sidebar shows it again.
            Navigated?.Invoke(this, current);
        }
    }

    private void Arrived(AppRoute route, object? parameter)
    {
        Current = route;
        CurrentParameter = parameter;
        _isParameterReplaced = false;
        Navigated?.Invoke(this, route);
    }
}
