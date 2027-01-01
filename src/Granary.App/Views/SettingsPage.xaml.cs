using Granary.App.Controls;
using Granary.App.Views.Settings;
using Granary.Core.Abstractions;
using Granary.Core.Texts;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Granary.App.Views;

/// <summary>
/// The settings (docs/ui-design.md, Settings): the profile's, the account's devices, and the app's own servers, downloads and
/// About. The parameter names the page to open first (<c>playback</c>, <c>subtitles</c>, <c>interface</c>, <c>home-screen</c>, <c>title-pages</c>,
/// <c>accessibility</c>, <c>profiles</c>, <c>devices</c>, <c>servers</c>, <c>downloads</c>, <c>about</c>). The mpv.conf editor opens in Playback's
/// place; leaving with unsaved edits in it asks first. The search at the top of the sidebar is in SettingsPage.Search.cs.
/// </summary>
public sealed partial class SettingsPage : Page, IDockSpace, ILeaveGuard, IPadSections
{
    private const string PlaybackPage = "playback";
    private const double ColumnWidth = 1120;

    // Each page by its tag: its view, made when it is first opened, and the name of the view's markup, which the search reads.
    private static readonly Dictionary<string, (string Markup, Func<UIElement> Make)> PageViews = new(StringComparer.Ordinal)
    {
        [PlaybackPage] = (nameof(PlaybackSettingsView), () => new PlaybackSettingsView()),
        ["subtitles"] = (nameof(LanguageSettingsView), () => new LanguageSettingsView()),
        ["interface"] = (nameof(InterfaceSettingsView), () => new InterfaceSettingsView()),
        ["home-screen"] = (nameof(HomeScreenSettingsView), () => new HomeScreenSettingsView()),
        ["title-pages"] = (nameof(TitlePagesSettingsView), () => new TitlePagesSettingsView()),
        ["accessibility"] = (nameof(AccessibilitySettingsView), () => new AccessibilitySettingsView()),
        ["profiles"] = (nameof(ProfilesSettingsView), () => new ProfilesSettingsView()),
        ["devices"] = (nameof(DevicesSettingsView), () => new DevicesSettingsView()),
        ["servers"] = (nameof(ServersSettingsView), () => new ServersSettingsView()),
        ["downloads"] = (nameof(DownloadsSettingsView), () => new DownloadsSettingsView()),
        ["about"] = (nameof(AboutSettingsView), () => new AboutSettingsView()),
    };

    private readonly Dictionary<string, UIElement> _views = [];
    // Set while one list clears the others' picks, so the clearing opens nothing.
    private bool _switchingLists;
    // The page that shows, or that the mpv.conf editor stands in for.
    private string _shownPage = PlaybackPage;

    // The mpv.conf editor while it is open, and whether the viewer let its unsaved edits go for a navigation.
    private MpvConfigEditorView? _editor;
    private bool _released;

    public SettingsPage()
    {
        Sidebar = App.Services.GetRequiredService<SidebarViewModel>();
        Search = new SettingsSearchViewModel(BuildSearchIndex, App.Services.GetRequiredService<ILogger<SettingsSearchViewModel>>());
        InitializeComponent();
        AutomationProperties.SetName(this, AppText.Get("web.settings.sidebar.title"));
        foreach (var (heading, pages, nameKey) in Groups())
        {
            NameGroup(heading, pages, AppText.Get(nameKey));
        }
        SetUpSearch();
    }

    // The sidebar's groups: each list of pages under its heading, and the key of the group's name.
    private (TextBlock Heading, ListView Pages, string NameKey)[] Groups() =>
    [
        (PlaybackGroup, Pages, "web.settings.nav.group.playback"),
        (AppearanceGroup, AppearancePages, "web.settings.nav.group.appearance"),
        (AccountGroup, AccountPages, "web.settings.nav.group.account"),
        (AppGroup, AppPages, "granary.settings.nav.group.app"),
    ];

    // A group's heading in capitals, as the web's CSS shows it, and its name as written for screen readers, which name its
    // list by it too.
    private static void NameGroup(TextBlock heading, ListView pages, string name)
    {
        heading.Text = AppText.Upper(name);
        AutomationProperties.SetName(heading, name);
        AutomationProperties.SetName(pages, name);
    }

    /// <summary>The profile the settings belong to, as the app's sidebar names it.</summary>
    public SidebarViewModel Sidebar { get; }

    /// <summary>Settings → Profiles shows to the household's primary profile, the only one the server lets manage it.</summary>
    public Visibility ShowsProfiles(ProfileItemViewModel? profile) => profile?.IsPrimary == true ? Visibility.Visible : Visibility.Collapsed;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        string page = e.Parameter as string ?? "playback";
        foreach (var list in Lists())
        {
            if (list.Items.OfType<ListViewItem>().FirstOrDefault(i => i.Tag as string == page && i.Visibility == Visibility.Visible) is { } item)
            {
                list.SelectedItem = item;
                return;
            }
        }
        Pages.SelectedItem = Pages.Items[0];
    }

    // A speed test left running would split the link with whatever plays next.
    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        foreach (var view in _views.Values.OfType<PlaybackSettingsView>())
        {
            view.ViewModel.StopSpeedTest();
            view.EditMpvConfigRequested -= OnEditMpvConfigRequested;
        }
        CloseEditor();
        // The servers and the app's updates outlive the page; its views let go of them.
        foreach (var view in _views.Values.OfType<IDisposable>())
        {
            view.Dispose();
        }
        _views.Clear();
        // The sidebar outlives the page too, and through the bindings it would keep the page's search, which leads back here.
        Bindings.StopTracking();
    }

    private async void OnPageSelected(object sender, SelectionChangedEventArgs e)
    {
        if (_switchingLists || sender is not ListView { SelectedItem: ListViewItem { Tag: string page } } list)
        {
            return;
        }
        try
        {
            // The editor stands in for Playback: another page closes it, asking first about unsaved edits.
            if (_editor is { } editor && !await editor.ViewModel.ConfirmDiscardAsync())
            {
                // The press that chose the page goes with it.
                _press.Forget();
                if (ReferenceEquals(_editor, editor))
                {
                    Select(Pages, PlaybackPage);
                }
                return;
            }
            CloseEditor();
            Select(list, page);
            Show(page);
            ShowMatch(page);
        }
        catch (Exception ex)
        {
            // async void: nothing may escape.
            App.Services.GetRequiredService<ILogger<SettingsPage>>().LogError(ex, "A settings page could not open");
        }
    }

    // One page is picked across all the lists.
    private void Select(ListView list, string page)
    {
        _switchingLists = true;
        try
        {
            foreach (var other in Lists().Where(other => !ReferenceEquals(other, list)))
            {
                other.SelectedItem = null;
            }
            list.SelectedItem = list.Items.OfType<ListViewItem>().FirstOrDefault(i => i.Tag as string == page);
        }
        finally
        {
            _switchingLists = false;
        }
    }

    private void Show(string page)
    {
        if (!_views.TryGetValue(page, out var view))
        {
            view = (PageViews.TryGetValue(page, out var known) ? known : PageViews[PlaybackPage]).Make();
            if (view is PlaybackSettingsView playback)
            {
                playback.EditMpvConfigRequested += OnEditMpvConfigRequested;
            }
            _views[page] = view;
        }
        _shownPage = page;
        // Devices takes the whole frame for its lists, as the web's.
        PageColumn.MaxWidth = page == "devices" ? double.PositiveInfinity : ColumnWidth;
        PageHost.Content = view;
        PageScroller.ChangeView(null, 0, null, disableAnimation: true);
    }

    // The editor in the Playback page's place, from the top; the Playback page stays as it was for the way back.
    private void OnEditMpvConfigRequested(object? sender, EventArgs e)
    {
        if (_editor is not null)
        {
            return;
        }
        _editor = new MpvConfigEditorView();
        _editor.Closed += OnEditorClosed;
        PageHost.Content = _editor;
        PageScroller.ChangeView(null, 0, null, disableAnimation: true);
    }

    private void OnEditorClosed(object? sender, EventArgs e)
    {
        var state = _editor?.ClosedWith ?? FocusState.Programmatic;
        CloseEditor();
        if (_views.GetValueOrDefault(PlaybackPage) is PlaybackSettingsView playback)
        {
            PageHost.Content = playback;
            playback.FocusEditMpvConfig(state);
        }
    }

    private void CloseEditor()
    {
        if (_editor is { } editor)
        {
            editor.Closed -= OnEditorClosed;
            _editor = null;
        }
        _released = false;
    }

    bool ILeaveGuard.AsksBeforeLeaving => !_released && _editor?.ViewModel.HasUnsavedChanges == true;

    async Task<bool> ILeaveGuard.ConfirmLeaveAsync()
    {
        _released = _editor is not { } editor || await editor.ViewModel.ConfirmDiscardAsync();
        return _released;
    }

    void ILeaveGuard.Rearm() => _released = false;

    private ListView[] Lists() => [.. Groups().Select(group => group.Pages)];

    // A game controller's bumpers go through the settings' pages, from one list on into the next.
    void IPadSections.StepSection(int by) => PadControls.StepRow(Lists(), by);

    // The settings' sidebar runs on beside the minimized player's bar; only the page ends above it.
    void IDockSpace.ReserveBottom(double height) => PageScroller.Margin = new Thickness(0, 0, 0, height);

    // Back to where the settings were opened from, or Home.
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
