using Granary.App.Controls;
using Granary.App.Views.Admin;
using Granary.Core.Abstractions;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;

namespace Granary.App.Views;

/// <summary>
/// The admin area (docs/ui-design.md, Admin): its own sidebar and the page picked in it. The parameter names the page to
/// open first (<see cref="AdminPages"/>); Back into the area returns to the page last shown. Its pages switch here, not in
/// the app's history, so Back to App leaves the area in one step.
/// </summary>
public sealed partial class AdminPage : Page, IDockSpace, IPadSections
{
    private AdminRequestsView? _requests;
    private AdminDashboardView? _dashboard;
    private AdminActivityView? _activity;
    private AdminInsightsView? _insights;
    private AdminIssuesView? _issues;
    private AdminUsersView? _users;
    private AdminUserDetailView? _detail;
    private int _navigation;
    private string? _requestedAccount;
    // The Users tab to show next: its own, or Invitations or Invite Codes when Open asked for one. A pick in the sidebar opens
    // the Users tab, as the web's link.
    private string _usersTabNext = AdminPages.Users;

    public AdminPage()
    {
        Sidebar = App.Services.GetRequiredService<AdminSidebarViewModel>();
        Issues = App.Services.GetRequiredService<AdminIssuesViewModel>();
        InitializeComponent();
    }

    public AdminIssuesViewModel Issues { get; }

    /// <summary>The sidebar's topics, and which are open. A page's own, so each visit starts with the open page's alone.</summary>
    public AdminTopics Topics { get; } = new();

    /// <summary>The build and the live count at the sidebar's foot and beside Activity.</summary>
    public AdminSidebarViewModel Sidebar { get; }

    // The web's section and build headings, which its CSS shows in capitals: by the rules of the language on screen.
    public string MonitorHeading => AppText.Upper(AppText.Get("web.admin.shell.nav.section.monitor"));

    public string ManageHeading => AppText.Upper(AppText.Get("web.admin.shell.nav.section.manage"));

    public string ConfigureHeading => AppText.Upper(AppText.Get("web.admin.shell.nav.section.configure"));

    public string BuildHeading => AppText.Upper(AppText.Get("web.admin.shell.sidebar.build.heading"));

    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        // Back from a title opened on Activity lands on Activity again, not on the page the area first opened with.
        string page = e.NavigationMode == NavigationMode.Back ? Sidebar.LastPage : e.Parameter as string ?? AdminPages.Dashboard;
        Open(page);
        if (page != AdminPages.Issues)
        {
            try
            {
                await Issues.OpenMenuAsync();
            }
            catch (Exception ex)
            {
                App.Services.GetRequiredService<ILogger<AdminPage>>().LogError("The issue count could not be shown: {Failure}", ex.GetType().Name);
            }
        }
    }

    // A page left is not shown again (Back makes a new one): its views stop, and every binding lets go of the shared sidebar.
    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        DeactivateAll();
        Issues.Close();
        _dashboard?.Release();
        _activity?.Release();
        _insights?.Release();
        _users?.Release();
        _detail?.Release();
        Bindings.StopTracking();
    }

    /// <summary>Shows one of the area's pages (<see cref="AdminPages"/>), as picking it in the sidebar does.</summary>
    public void Open(string page)
    {
        // Invitations and Invite Codes are tabs of Users, as the web's /admin/users?tab=invitations and ?tab=invite-codes.
        bool usersTab = page is AdminPages.Invitations or AdminPages.InviteCodes;
        _usersTabNext = usersTab ? page : AdminPages.Users;
        string tag = usersTab ? AdminPages.Users : page;
        var (list, item) = Lists.SelectMany(list => list.Items.OfType<ListViewItem>().Select(item => (list, item)))
            .FirstOrDefault(entry => entry.item.Tag as string == tag);
        if (item is null)
        {
            (list, item) = (Pages, (ListViewItem)Pages.Items[0]);
        }
        if (ReferenceEquals(list.SelectedItem, item))
        {
            Topics.Arrive(tag);
            if (tag == AdminPages.Users)
            {
                DeactivateAll();
                ShowUsersAgain();
            }
            return;
        }
        list.SelectedItem = item;
    }

    // The sidebar's sections and its topics are lists of their own that share one pick.
    private ListView[] Lists => [Pages, LogPages, ManagePages, UserPages, MorePages, ConfigurePages];

    private async void OnPageSelected(object sender, SelectionChangedEventArgs e)
    {
        if (sender is not ListView { SelectedItem: ListViewItem { Tag: string page } } picked)
        {
            return;
        }
        foreach (var list in Lists.Where(list => !ReferenceEquals(list, picked)))
        {
            list.SelectedItem = null;
        }
        DeactivateAll();
        Topics.Arrive(page);
        Sidebar.LastPage = page;
        try
        {
            switch (page)
            {
                case AdminPages.Tasks:
                    var tasks = new AdminTasksView();
                    Show(tasks);
                    await tasks.ActivateAsync();
                    break;
                case AdminPages.Activity:
                    _activity ??= new AdminActivityView();
                    Show(_activity);
                    await _activity.ActivateAsync();
                    break;
                case AdminPages.Logs:
                    var logs = new AdminLogsView(TakeLogSession());
                    Show(logs);
                    await logs.ActivateAsync();
                    break;
                case AdminPages.Insights:
                    if (_insights is null)
                    {
                        _insights = new AdminInsightsView();
                        _insights.DashboardRequested += (_, _) => Open(AdminPages.Dashboard);
                        _insights.UserRequested += (_, id) =>
                        {
                            _requestedAccount = id;
                            Open(AdminPages.Users);
                        };
                    }
                    Show(_insights);
                    await _insights.ActivateAsync();
                    break;
                case AdminPages.Diagnostics:
                    var diagnostics = new AdminDiagnosticsView();
                    diagnostics.SessionRequested += (_, id) => OpenPlaybackLog(diagnostics.ViewModel.Server, id);
                    Show(diagnostics);
                    await diagnostics.ActivateAsync();
                    break;
                case AdminPages.Issues:
                    _issues = new AdminIssuesView(Issues, () => PageScroller.ChangeView(null, 0, null, disableAnimation: true));
                    Show(_issues);
                    await Issues.EnterQueueAsync();
                    break;
                case AdminPages.Libraries:
                    var libraries = new AdminLibrariesView();
                    Show(libraries);
                    await libraries.ActivateAsync();
                    break;
                case AdminPages.Users:
                    var requested = _requestedAccount;
                    _requestedAccount = null;
                    int visit = _navigation;
                    await ShowUsersAsync();
                    if (visit == _navigation && requested is not null && _users is { } users && ReferenceEquals(PageHost.Content, users)
                        && users.ViewModel.Actor is not null && users.Tab == AdminPages.Users)
                    {
                        OpenUser(users, requested);
                    }
                    break;
                case AdminPages.Devices:
                    var devices = new AdminDevicesView();
                    devices.JumpRequested += ShowAdminPages;
                    devices.UserRequested += id =>
                    {
                        _requestedAccount = id;
                        Open(AdminPages.Users);
                    };
                    Show(devices);
                    await devices.ActivateAsync();
                    break;
                case AdminPages.Requests:
                    _requests = new AdminRequestsView();
                    Show(_requests);
                    await _requests.ActivateAsync();
                    break;
                case AdminPages.Downloads:
                    var downloads = new AdminDownloadsView();
                    Show(downloads);
                    await downloads.ActivateAsync();
                    break;
                default:
                    _dashboard ??= CreateDashboard();
                    Show(_dashboard);
                    await _dashboard.ActivateAsync();
                    break;
            }
            // What the page read itself spares the sidebar its own reads.
            await Sidebar.RefreshAsync();
        }
        catch (Exception ex)
        {
            // async void: nothing may escape. Failed reads are the page's to show; this is anything else.
            App.Services.GetRequiredService<ILogger<AdminPage>>().LogError(ex, "The admin page {Page} could not be shown", page);
        }
    }

    // The area's sidebar runs on beside the minimized player's bar, its build at the window's foot; only the page ends above it.
    void IDockSpace.ReserveBottom(double height) => PageScroller.Margin = new Thickness(0, 0, 0, height);

    // A game controller's bumpers go through the area's pages.
    void IPadSections.StepSection(int by) => PadControls.StepRow(Lists, by);

    private void DeactivateAll()
    {
        _navigation++;
        if (PageHost.Content is AdminLogsView logs)
        {
            logs.Deactivate();
        }
        _requests?.Deactivate();
        _requests = null;
        if (PageHost.Content is AdminDiagnosticsView diagnostics)
        {
            diagnostics.Deactivate();
        }
        _dashboard?.Deactivate();
        _activity?.Deactivate();
        if (PageHost.Content is AdminTasksView tasks)
        {
            tasks.Deactivate();
        }
        _insights?.Deactivate();
        if (PageHost.Content is AdminDownloadsView downloads)
        {
            downloads.Deactivate();
        }
        _issues?.Release();
        _issues = null;
        if (PageHost.Content is AdminLibrariesView libraries)
        {
            libraries.Deactivate();
        }
        _users?.Deactivate();
        if (PageHost.Content is AdminDevicesView devices)
        {
            devices.Deactivate();
        }
        CloseDetail();
    }

    // Users picked again, as Open asks for another of its tabs: async void, so nothing may escape.
    private async void ShowUsersAgain()
    {
        try
        {
            await ShowUsersAsync();
        }
        catch (Exception ex)
        {
            App.Services.GetRequiredService<ILogger<AdminPage>>().LogError(ex, "Users could not be shown");
        }
    }

    // Users picked while it is already picked, which changes no selection: from an account or another tab back to the
    // list, as the web's sidebar link does.
    private void OnUsersTapped(object sender, TappedRoutedEventArgs e)
    {
        if (ReferenceEquals(UserPages.SelectedItem, sender) && (_detail is not null || _users?.Tab is AdminPages.Invitations or AdminPages.InviteCodes))
        {
            Open(AdminPages.Users);
        }
    }

    private Task ShowUsersAsync()
    {
        var users = _users ??= CreateUsers();
        users.ShowTab(_usersTabNext);
        _usersTabNext = AdminPages.Users;
        Sidebar.LastPage = users.Tab;
        Show(users);
        return users.ActivateAsync();
    }

    private AdminUsersView CreateUsers()
    {
        var users = new AdminUsersView();
        users.UserRequested += (_, id) => OpenUser(users, id);
        // Back into the area returns to the tab last shown.
        users.TabChanged += (_, page) =>
        {
            if (page != AdminPages.Users)
            {
                _navigation++;
            }
            Sidebar.LastPage = page;
        };
        return users;
    }

    // An account opens in place of the list, under Users in the sidebar, as the web's /admin/users/{id}.
    private async void OpenUser(AdminUsersView users, string id)
    {
        try
        {
            _navigation++;
            users.Deactivate();
            CloseDetail();
            var detail = _detail = new AdminUserDetailView();
            detail.BackRequested += async (_, _) =>
            {
                CloseDetail();
                Show(users);
                await users.ReturnAsync();
            };
            Show(detail);
            var list = users.ViewModel;
            await detail.OpenAsync(list.Actor, id, list.Capabilities, list.Groups, list.ViewerIsOwner);
        }
        catch (Exception ex)
        {
            // async void: nothing may escape.
            App.Services.GetRequiredService<ILogger<AdminPage>>().LogError(ex, "An account could not be opened");
        }
    }

    private void CloseDetail()
    {
        _detail?.Deactivate();
        _detail?.Release();
        _detail = null;
    }

    private void Show(UIElement view)
    {
        PageHost.Content = view;
        PageScroller.ChangeView(null, 0, null, disableAnimation: true);
    }

    private AdminDashboardView CreateDashboard()
    {
        var dashboard = new AdminDashboardView();
        dashboard.ViewModel.ActivityRequested += (_, _) => Open(AdminPages.Activity);
        return dashboard;
    }

    // Back to where the admin area was opened from, or Home.
    private void OnBackClick(object sender, RoutedEventArgs e)
    {
        var navigation = App.Services.GetRequiredService<INavigationService>();
        if (navigation.CanGoBack)
        {
            navigation.GoBack();
        }
        else
        {
            navigation.NavigateTo(AppRoute.Home);
        }
    }
}
