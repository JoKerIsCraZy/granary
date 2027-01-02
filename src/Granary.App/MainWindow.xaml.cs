using System.ComponentModel;
using Granary.App.Controls;
using Granary.App.Services;
using Granary.App.Views;
using Granary.Core.Abstractions;
using Granary.Core.Navigation;
using Granary.Core.Playback;
using Granary.Core.Plugins;
using Granary.Core.Texts;
using Granary.Core.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Dispatching;
using Windows.UI;

namespace Granary.App;

public sealed partial class MainWindow : Window
{
    private const string LibraryTagPrefix = SidebarLayout.LibraryTagPrefix;
    private const string ListTagPrefix = "List:";
    private const string AppTagPrefix = "PluginApp:";

    // How long a closing window waits for the player's stop; the stop itself keeps trying for longer.
    private static readonly TimeSpan StopBudget = TimeSpan.FromSeconds(4);

    // The web's delay before the rail opens under the pointer, so passing over it opens nothing.
    private static readonly TimeSpan RailHoverDelay = TimeSpan.FromMilliseconds(150);

    private readonly NavigationService _navigation;
    private readonly Granary.Core.Issues.IssueReporting _issues;
    private readonly PlaybackWarmUp _warmUp;
    private readonly IUiDispatcher _dispatcher;
    private readonly PlaybackStops _stops;
    private readonly Granary.Core.WatchParty.WatchPartySession _room;
    private readonly QuietCollections _collections;
    private readonly ILogger<MainWindow> _logger;
    private readonly DispatcherQueueTimer _railHover;
    private bool _closeAfterStops;
    private bool _isRail;
    private readonly Granary.Core.LiveTv.LiveTvChoices _liveTvChoices;
    // The page on screen that says whether it wants the sidebar's room.
    private IWantsRoom? _roomPage;
    private bool _showsPageBack;

    // The start screen leaves once its intro has played and the first page has what it shows, or after this at the
    // latest, so a slow server or a failure does not keep the app hidden; it fades out this fast.
    private static readonly TimeSpan StartupLimit = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan SplashFade = TimeSpan.FromMilliseconds(300);

    private readonly CancellationTokenSource _updatesRun = new();

    public MainWindow(NavigationService navigation, ShellViewModel shell, SidebarViewModel sidebar, SidebarSections sections,
        SidebarLayout layout, NotificationBadge notifications, RequestsFeature requests, PlaybackStops stops, AppUpdatesViewModel updates,
        Granary.Core.WatchParty.WatchPartyFeature watchParty, Granary.Core.WatchParty.WatchPartySession room,
        Granary.Core.ViewModels.Detail.TrailerOverlayViewModel trailers, WindowModeService modes, QuietCollections collections,
        ILogger<MainWindow> logger, Granary.Core.Theme.ServerAccent brand,
        Granary.Core.ViewModels.Admin.ServerActivityViewModel activity,
        Granary.Core.Downloads.DownloadsFeature downloads, Granary.Core.ViewModels.Downloads.DownloadActivity downloadActivity,
        Granary.Core.ViewModels.Downloads.DownloadNotices downloadNotices, IUiDispatcher dispatcher,
        Granary.Core.ViewModels.RemoteIndicatorViewModel remote, Granary.Core.Remote.RemoteReceiver receiver,
        Granary.Core.Issues.IssueReporting issues, PluginApps apps, PlaybackWarmUp warmUp, Granary.Core.LiveTv.LiveTvFeature liveTv,
        Granary.Core.LiveTv.LiveTvChoices liveTvChoices)
    {
        _warmUp = warmUp;
        Layout = layout;
        Activity = activity;
        Remote = remote;
        _receiver = receiver;
        _modes = modes;
        Trailers = trailers;
        Updates = updates;
        _navigation = navigation;
        _issues = issues;
        _dispatcher = dispatcher;
        _stops = stops;
        _room = room;
        _collections = collections;
        _logger = logger;
        Shell = shell;
        Sidebar = sidebar;
        _brand = brand;
        Sections = sections;
        Notifications = notifications;
        Requests = requests;
        WatchParty = watchParty;
        Apps = apps;
        LiveTv = liveTv;
        _liveTvChoices = liveTvChoices;
        Downloads = downloads;
        DownloadsActivity = downloadActivity;
        DownloadNotices = downloadNotices;
        InitializeComponent();
        InitializeTrailers();
        InitializeThemeMusic();
        _railHover = DispatcherQueue.CreateTimer();
        _railHover.Interval = RailHoverDelay;
        _railHover.IsRepeating = false;
        _railHover.Tick += (_, _) => OpenRail();
        Navigation.Loaded += (_, _) =>
        {
            FollowRailPointer();
            ShowScrollBarOnHover();
        };
        // A restart into an update closes the window as the user would; the update is handed over as it closes.
        Updates.CloseRequested += (_, _) => Close();
        Closed += (_, _) =>
        {
            _updatesRun.Cancel();
            Updates.OnExiting();
            WaitForPlaybackChoices();
        };
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        StyleCaptionButtons();
        InitializeFullScreen();
        InitializeWordmark();
        Root.SizeChanged += (_, e) => GlowEdge.Visibility = e.NewSize.Width >= 1024 ? Visibility.Visible : Visibility.Collapsed;
        ContentFrame.Navigated += KeepInWindow;
        InitializeRemote();
        InitializeController();
        InitializeActivity();
        InitializeDownloads();
        InitializePhoneRemote();
        // The exe carries the icon too (ApplicationIcon); an unpackaged window still has to be given it.
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", "Logo", "granary.ico"));
        // Where it was closed last, as it was; the first time where Windows places it.
        if (!_modes.OpenAtLastPlace())
        {
            AppWindow.Resize(new Windows.Graphics.SizeInt32(1440, 900));
        }
        AppWindow.Closing += OnClosing;

        _navigation.Attach(ContentFrame);
        _navigation.AttachPlayer(this);
        _navigation.TransitionFor = TransitionFor;
        _navigation.Navigated += OnNavigated;
        Shell.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ShellViewModel.IsSignedIn))
            {
                ShowChrome(_navigation.Current);
            }
        };
        Sidebar.Libraries.CollectionChanged += (_, _) => ShowLibraries();
        _issues.Changed += (_, _) => _dispatcher.Post(ShowSections);
        Sections.PropertyChanged += (_, _) => ShowSections();
        Layout.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SidebarLayout.Revision))
            {
                ArrangeSections();
                ShowSections();
            }
        };
        Requests.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(RequestsFeature.IsEnabled))
            {
                ShowSections();
            }
        };
        WatchParty.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Granary.Core.WatchParty.WatchPartyFeature.IsAvailable))
            {
                ShowSections();
            }
        };
        Apps.PropertyChanged += (_, _) => ShowApps();
        LiveTv.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Granary.Core.LiveTv.LiveTvFeature.IsAvailable))
            {
                ShowSections();
            }
        };
        Notifications.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(NotificationBadge.IsAvailable))
            {
                ShowSections();
            }
        };
        // Its refresh can end on any thread.
        Downloads.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Granary.Core.Downloads.DownloadsFeature.IsOffered))
            {
                _dispatcher.Post(ShowSections);
            }
        };
        ShowLibraries();
    }

    /// <summary>Routes by session state; the app starts it once the window is up.</summary>
    public ShellViewModel Shell { get; }

    public SidebarViewModel Sidebar { get; }

    /// <summary>Which sidebar sections are folded away.</summary>
    public SidebarSections Sections { get; }

    /// <summary>The profile's hidden entries and their order (Settings → Navigation &amp; Cards → Sidebar).</summary>
    public SidebarLayout Layout { get; }

    // The fold buttons' parameters.
    public SidebarSection LibrariesSection => SidebarSection.Libraries;

    public SidebarSection DiscoverSection => SidebarSection.Discover;

    public SidebarSection YourStuffSection => SidebarSection.YourStuff;

    public SidebarSection AppsSection => SidebarSection.Apps;

    /// <summary>The sidebar's Notifications entry and its unread count.</summary>
    public NotificationBadge Notifications { get; }

    /// <summary>Whether the sidebar shows Requests.</summary>
    public RequestsFeature Requests { get; }

    /// <summary>Whether the sidebar shows Watch Party.</summary>
    public Granary.Core.WatchParty.WatchPartyFeature WatchParty { get; }

    /// <summary>The plugins' pages the sidebar lists under APPS.</summary>
    public PluginApps Apps { get; }

    /// <summary>Whether the sidebar shows Live TV.</summary>
    public Granary.Core.LiveTv.LiveTvFeature LiveTv { get; }

    /// <summary>Whether the sidebar shows Downloads.</summary>
    public Granary.Core.Downloads.DownloadsFeature Downloads { get; }

    /// <summary>Granary's own updates: the notice of one that is ready (docs/release.md).</summary>
    public AppUpdatesViewModel Updates { get; }

    // Instance methods because x:Bind function bindings call them on the window.
    public string ProfileMenuName(string profileName, bool signingOut, string signOutError) =>
        SidebarViewModel.ProfileMenuName(profileName, signingOut, signOutError);

    /// <summary>The profile's name, or "Signing out…" while a sign-out runs.</summary>
    public string ProfileLabel(string profileName, bool signingOut) => SidebarViewModel.ProfileLabel(profileName, signingOut);

    public bool IsIdle(bool running) => !running;

    public Visibility HasText(string text) => string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;

    public string NotificationsName(int unread) => unread > 0
        ? AppText.Get("granary.shell.notificationsUnread", ("count", unread))
        : AppText.Get("web.shell.sidebar.notifications");

    // The library entries follow the header; NavigationView has no item template for mixed static and bound items.
    private void ShowLibraries()
    {
        var items = Navigation.MenuItems;
        foreach (var stale in items.OfType<NavigationViewItem>().Where(IsLibraryItem).ToList())
        {
            items.Remove(stale);
        }
        int index = items.IndexOf(LibrariesHeader) + 1;
        foreach (var library in Sidebar.Libraries)
        {
            var item = new NavigationViewItem
            {
                Content = library.Name,
                Tag = LibraryTagPrefix + library.Id,
                Icon = new FontIcon { Glyph = LibraryGlyph(library.Type) },
            };
            // The viewer is about to open it.
            item.PointerEntered += (_, _) => _ = Ahead.PointAtAsync(PointedBy.Pointer, library.Id, Scale);
            item.PointerExited += (_, _) => Ahead.PointAway(PointedBy.Pointer, library.Id);
            item.GotFocus += (_, _) => _ = Ahead.PointAtAsync(PointedBy.Focus, library.Id, Scale);
            item.LostFocus += (_, _) => Ahead.PointAway(PointedBy.Focus, library.Id);
            items.Insert(index++, item);
        }
        ArrangeSections();
        ShowEntries();
    }

    // The plugins' pages follow the last header, in the web's groups (PluginAppGroup): the categories' names stand between
    // them once there are two or more.
    private void ShowApps()
    {
        var items = Navigation.MenuItems;
        int start = items.IndexOf(AppsHeader) + 1;
        while (items.Count > start)
        {
            items.RemoveAt(items.Count - 1);
        }
        foreach (var group in PluginAppGroup.Of(Apps.Links))
        {
            if (group.Title.Length > 0)
            {
                items.Add(new NavigationViewItemHeader
                {
                    Style = (Style)Application.Current.Resources["SiloNavigationSectionHeaderStyle"],
                    Content = new SidebarSectionHeader { Label = group.Title, IsFoldable = false },
                });
            }
            foreach (var app in group.Apps)
            {
                var entry = new NavigationViewItem
                {
                    Content = app.Label,
                    Tag = AppTagPrefix + app.Key,
                    Icon = new FontIcon { Glyph = SidebarGlyphs.PluginApp },
                };
                // As the web's: which plugin the page is of.
                ToolTipService.SetToolTip(entry, app.PluginId);
                items.Add(entry);
            }
        }
        ShowEntries();
    }

    // Entries came or went: headers, folds and the entry of the page shown follow.
    private void ShowEntries()
    {
        ShowHeaders();
        ShowSections();
        if (_navigation.Current is { } route)
        {
            SelectItem(route, _navigation.CurrentParameter);
        }
    }

    // The sidebar's scroll bar shows only under the mouse, as the web's. The entries and the footer each scroll in a window
    // too short for them, in scrollers of NavigationView's template, found once that is up.
    private void ShowScrollBarOnHover()
    {
        if (FindDescendant<SplitView>(Navigation)?.Pane is not { } pane)
        {
            return;
        }
        foreach (var scroller in Descendants<ScrollViewer>(pane))
        {
            HoverScrollBar.SetIsEnabled(scroller, true);
        }
    }

    // The icon-only rail of a detail page opens over the page while the mouse rests on it, as the web's does: the pane
    // is the NavigationView's SplitView pane, found once the template is up.
    private void FollowRailPointer()
    {
        if (FindDescendant<SplitView>(Navigation)?.Pane is not { } pane)
        {
            _logger.LogWarning("The sidebar's pane was not found; the rail does not open under the pointer");
            return;
        }
        // Handled ones too: a button under the mouse (a section's header) marks its own pointer events handled, and a mouse
        // leaving the pane over one left the pane open.
        pane.AddHandler(UIElement.PointerEnteredEvent, new PointerEventHandler((_, e) =>
        {
            if (_isRail && !Navigation.IsPaneOpen && e.Pointer.PointerDeviceType is PointerDeviceType.Mouse or PointerDeviceType.Pen)
            {
                _railHover.Start();
            }
        }), handledEventsToo: true);
        pane.AddHandler(UIElement.PointerExitedEvent, new PointerEventHandler((_, e) =>
        {
            // PointerExited bubbles: the parts of the pane change as it opens (the headers turn into fold buttons), and the
            // one the mouse was on can report it left. Only a mouse outside the pane as shown has left it, as the web's
            // mouseleave; reacting to the rest closed the pane under the mouse and opened it again, on and off.
            if (!IsOverPane(pane, e))
            {
                CloseRail();
            }
        }), handledEventsToo: true);
        // And whatever the pane heard: a mouse moving beside the open rail has left it.
        Root.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler((_, e) =>
        {
            if (_isRail && (Navigation.IsPaneOpen || _railHover.IsRunning) && !IsOverPane(pane, e))
            {
                CloseRail();
            }
        }), handledEventsToo: true);
    }

    private void CloseRail()
    {
        _railHover.Stop();
        if (_isRail && Navigation.IsPaneOpen)
        {
            Navigation.IsPaneOpen = false;
        }
    }

    // The pane is as wide as the open pane even as the rail, which shows only its first CompactPaneLength.
    private bool IsOverPane(UIElement pane, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(pane).Position;
        double width = Navigation.IsPaneOpen ? Navigation.OpenPaneLength : Navigation.CompactPaneLength;
        return point.X >= 0 && point.X < width && point.Y >= 0 && point.Y < pane.ActualSize.Y;
    }

    private void OpenRail()
    {
        if (_isRail)
        {
            Navigation.IsPaneOpen = true;
        }
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject => Descendants<T>(root).FirstOrDefault();

    // The outermost ones, in the order of the tree: not one inside another.
    private static IEnumerable<T> Descendants<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            foreach (var found in child is T match ? [match] : Descendants<T>(child))
            {
                yield return found;
            }
        }
    }

#if DEBUG
    // A developer's quiet start (--no-activate): the window is never activated by itself.
    private bool _startsQuietly;

    /// <summary>
    /// Readies the window for a start without activation (<c>--no-activate</c>). It binds the x:Bind markup now, which a
    /// window does when it is first activated: one that never is would show its sidebar without its labels. And the start
    /// leaves the focus alone: placed on the first page, it brought the window forward. A page that takes the focus by
    /// itself as it opens (Add server focuses its first box) still does, and comes forward.
    /// </summary>
    internal void StartQuietly()
    {
        _startsQuietly = true;
        Bindings.Update();
    }
#endif

    /// <summary>
    /// Plays the mark's intro over the window until the shell has <paramref name="started"/> and its first page has what it
    /// shows; a longer wait runs the loading loop meanwhile, and <see cref="StartupLimit"/> ends it in any case. Then the
    /// first page gets focus, for a remote's arrows.
    /// </summary>
    public async void ShowStartup(Task started)
    {
        var input = InputSoFar();
        try
        {
            var limit = Task.Delay(StartupLimit);
            var ready = StartupReadyAsync(started);
            _ = PrepareLibrariesOnceAsync(ready);
            await SplashMark.PlayIntroAsync();
            if (!ready.IsCompleted && !limit.IsCompleted)
            {
                SplashMark.IsLoading = true;
            }
            await Task.WhenAny(ready, limit);
        }
        catch (Exception ex)
        {
            // Never the start's to fail: the app shows at once.
            _logger.LogWarning(ex, "The start screen ended early");
        }
        HideSplash();
#if DEBUG
        if (!_startsQuietly)
#endif
        {
            PlaceStartFocus(input);
        }
        // Updates are looked for once the app shows, so the first page's requests go first.
        await Updates.RunAsync(_updatesRun.Token);
    }

    // The first libraries load behind the intro, after the first page has all it asked for.
    private async Task PrepareLibrariesOnceAsync(Task ready)
    {
        await ready;
        await LibrariesReadAsync();
        // In the order the sidebar shows them, which the viewer may have changed.
        var shown = Navigation.MenuItems.OfType<NavigationViewItem>().Where(IsLibraryItem).Select(item => ((string)item.Tag)[LibraryTagPrefix.Length..]);
        await Ahead.PrepareAsync(shown.Take(LibraryAhead.AtStart).ToList(), Scale);
    }

    // The sidebar reads its libraries by itself, and at a first start only once someone signed in.
    private async Task LibrariesReadAsync()
    {
        var read = new TaskCompletionSource();
        void OnChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(SidebarViewModel.AreLibrariesLoaded) && Sidebar.AreLibrariesLoaded)
            {
                read.TrySetResult();
            }
        }
        Sidebar.PropertyChanged += OnChanged;
        if (!Sidebar.AreLibrariesLoaded)
        {
            await read.Task;
        }
        Sidebar.PropertyChanged -= OnChanged;
    }

    private static LibraryAhead Ahead => App.Services.GetRequiredService<LibraryAhead>();

    private double Scale => Root.XamlRoot?.RasterizationScale ?? 1;

    // The page's own load reports its failures; the start screen only waits for it, done or not.
    private async Task StartupReadyAsync(Task started)
    {
        await Task.WhenAny(started);
        if (ShownPage is IStartupContent page)
        {
            await Task.WhenAny(page.Ready);
        }
    }

    private void HideSplash()
    {
        SplashMark.IsLoading = false;
        Splash.IsHitTestVisible = false;
        var visual = ElementCompositionPreview.GetElementVisual(Splash);
        var fade = visual.Compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(1, 0);
        fade.Duration = SplashFade;
        var batch = visual.Compositor.CreateScopedBatch(CompositionBatchTypes.Animation);
        visual.StartAnimation(nameof(Visual.Opacity), fade);
        batch.End();
        batch.Completed += (_, _) => Splash.Visibility = Visibility.Collapsed;
    }

    // Between a title's page (the rail) and any other (the open pane) the sidebar changes its width, and the content with
    // it: with the frame's own transition the old page squeezed or stretched while the pane moved, and the new one jumped in
    // after it. Without one the new page is there in the next frame, at its full width, and only the pane moves beside it.
    // Home and the library are there at once; the frame would only move their empty stop.
    private NavigationTransitionInfo? TransitionFor(AppRoute target)
    {
        if (target is AppRoute.Home or AppRoute.Library)
        {
            return new SuppressNavigationTransitionInfo();
        }
        bool fromPane = _navigation.Current is { } current && ShowsPane(current);
        return Shell.IsSignedIn && fromPane && ShowsPane(target) && IsRailNext(target) != _isRail
            ? new SuppressNavigationTransitionInfo()
            : null;
    }

    // Home and the library lie over the frame from their first visit on. Not put there by their stop: as the first page opens,
    // the frame does not know its parent yet.
    private void KeepInWindow(object sender, NavigationEventArgs e)
    {
        if (e.Content is PageStop stop && !Stage.Children.Contains(stop.Kept))
        {
            Stage.Children.Add(stop.Kept);
        }
    }

    /// <summary>The page the viewer sees: the frame's, or the one kept in the window that its stop stands for.</summary>
    private object? ShownPage => ContentFrame.Content is PageStop stop ? stop.Kept : ContentFrame.Content;

    private static bool ShowsPane(AppRoute route) => route is not (AppRoute.Player or AppRoute.Settings or AppRoute.Admin or AppRoute.Reader);

    // Opening or closing the pane, by the window or by the rail's pointer or a click beside it, turns the headers between
    // fold buttons and dividers, the folded sections' entries between hidden and shown, and the top between the server's
    // name or wordmark and its mark.
    private void OnPaneOpening(NavigationView sender, object args) => ShowPaneParts(open: true);

    private void OnPaneClosing(NavigationView sender, NavigationViewPaneClosingEventArgs args) => ShowPaneParts(open: false);

    private void ShowPaneParts(bool open)
    {
        ShowHeaders(open);
        ShowSections(open);
        PlaceDock(animate: true, open);
        ShowBrand(open);
        ShowProfileAvatar(open);
        // Over the rail's pane while it is open over the page, the disc would sit on the sidebar.
        PageBackButton.Visibility = _showsPageBack && !(_isRail && open) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnPageBackClick(object sender, RoutedEventArgs e) => _navigation.GoBack();

    // The rail's slot is narrower than the open pane's: there the 28 px avatar was cut off at its edge, so the rail shows it at
    // 24 px, its middle on the other icons' line.
    private void ShowProfileAvatar(bool open)
    {
        double size = open ? 28 : 24;
        ProfileItemAvatar.Width = size;
        ProfileItemAvatar.Height = size;
        ProfileItemAvatar.FontSize = open ? 12 : 11;
        ProfileItemContent.Margin = new Thickness(open ? -6 : -4, 0, 0, 0);
    }

    // A folded section hides its entries, all but the page shown, so the sidebar still says where the viewer is. The
    // icon-only pane shows them all, as the web's rail does: it has no headers to open them by. Requests, Live TV and
    // Notifications show only while the server offers them, and an entry the profile hid not at all but while it is the
    // page shown; a section with nothing left to show loses its header too. Downloads shows while the server offers them or the
    // profile has some on this PC. A category's name among the apps folds with them.
    private void ShowSections() => ShowSections(Navigation.IsPaneOpen);

    private void ShowSections(bool open)
    {
        bool shown = true;
        NavigationViewItemHeader? header = null;
        var available = new Dictionary<NavigationViewItemHeader, bool>();
        foreach (object item in Navigation.MenuItems)
        {
            if (item is NavigationViewItemHeader sectionHeader && SectionOf(sectionHeader) is { } section)
            {
                header = sectionHeader;
                available[header] = false;
                shown = Sections.IsExpanded(section) || !open;
            }
            else if (item is NavigationViewItemHeader category)
            {
                category.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
            }
            else if (item is NavigationViewItem entry)
            {
                bool current = ReferenceEquals(entry, Navigation.SelectedItem);
                bool kept = IsOffered(entry) && (current || !(entry.Tag is string tag && Layout.IsHidden(tag)));
                entry.Visibility = kept && (shown || current) ? Visibility.Visible : Visibility.Collapsed;
                if (header is not null && kept)
                {
                    available[header] = true;
                }
            }
        }
        foreach (var (sectionHeader, hasEntries) in available)
        {
            sectionHeader.Visibility = hasEntries ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    // Each section's entries in the profile's order (SidebarLayout), moved only when that differs from the order shown. The
    // apps stay as the server lists them.
    private void ArrangeSections()
    {
        var items = Navigation.MenuItems;
        foreach (var sectionHeader in new[] { LibrariesHeader, DiscoverHeader, YourStuffHeader })
        {
            int start = items.IndexOf(sectionHeader) + 1;
            var entries = items.Skip(start).TakeWhile(item => item is NavigationViewItem).Cast<NavigationViewItem>().ToList();
            if (entries.DistinctBy(entry => entry.Tag as string).Count() != entries.Count)
            {
                // A library the server lists twice: the section stays as it comes.
                continue;
            }
            var order = Layout.Arrange(SectionOf(sectionHeader)!.Value, DefaultOrder(entries));
            var arranged = order.Select(tag => entries.First(entry => entry.Tag as string == tag)).ToList();
            if (arranged.SequenceEqual(entries))
            {
                continue;
            }
            var selected = Navigation.SelectedItem;
            foreach (var entry in entries)
            {
                items.Remove(entry);
            }
            for (int index = 0; index < arranged.Count; index++)
            {
                items.Insert(start + index, arranged[index]);
            }
            if (selected is not null && !ReferenceEquals(Navigation.SelectedItem, selected))
            {
                Navigation.SelectedItem = selected;
            }
        }
    }

    // The order a section's entries come in: the libraries as the server lists them, the others as the sidebar declares them.
    private List<string> DefaultOrder(IReadOnlyList<NavigationViewItem> entries)
    {
        var tags = entries.Select(entry => entry.Tag as string ?? "").ToList();
        var declared = Sidebar.Libraries.Select(SidebarLayout.TagOf).Concat(SidebarLayout.Entries.Select(entry => entry.Tag)).ToList();
        return [.. tags.OrderBy(tag => declared.IndexOf(tag) is var index and >= 0 ? index : int.MaxValue)];
    }

    private SidebarSection? SectionOf(NavigationViewItemHeader header) =>
        ReferenceEquals(header, LibrariesHeader) ? SidebarSection.Libraries
        : ReferenceEquals(header, DiscoverHeader) ? SidebarSection.Discover
        : ReferenceEquals(header, YourStuffHeader) ? SidebarSection.YourStuff
        : ReferenceEquals(header, AppsHeader) ? SidebarSection.Apps
        : null;

    private bool IsOffered(NavigationViewItem item) => item.Tag switch
    {
        nameof(AppRoute.Requests) => Requests.IsEnabled,
        nameof(AppRoute.WatchParty) => WatchParty.IsAvailable,
        nameof(AppRoute.LiveTv) => LiveTv.IsAvailable,
        nameof(AppRoute.Notifications) => Notifications.IsAvailable,
        nameof(AppRoute.Issues) => _issues.Status?.CanReport == true,
        nameof(AppRoute.Downloads) => Downloads.IsOffered,
        _ => true,
    };

    private static bool IsLibraryItem(NavigationViewItem item) =>
        item.Tag is string tag && tag.StartsWith(LibraryTagPrefix, StringComparison.Ordinal);

    private static string LibraryGlyph(string type) => SidebarGlyphs.Library(type);

    private void StyleCaptionButtons()
    {
        var titleBar = AppWindow.TitleBar;
        titleBar.ButtonBackgroundColor = Colors.Transparent;
        titleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
        titleBar.ButtonForegroundColor = CaptionForeground;
        titleBar.ButtonInactiveForegroundColor = CaptionInactiveForeground;
        titleBar.ButtonHoverBackgroundColor = Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF);
        titleBar.ButtonHoverForegroundColor = Colors.White;
        titleBar.ButtonPressedBackgroundColor = Color.FromArgb(0x29, 0xFF, 0xFF, 0xFF);
        titleBar.ButtonPressedForegroundColor = Colors.White;
    }

    private void OnNavigated(object? sender, AppRoute route)
    {
        _collections.Use();
        // A trailer belongs to the page it was opened from.
        Trailers.Close();
        FollowRoomPage(ShownPage as IWantsRoom);
        ShowChrome(route);
        ShowDockSpace();
        SelectItem(route, _navigation.CurrentParameter);
        RefreshNotifications();
        _warmUp.Shown(route);
    }

    // The unread count and the plugins' apps are read again on the way through the app, at most every half minute, as the
    // web's sidebar does; whether the server takes requests, offers rooms or Live TV, or lets the profile download once per
    // profile. Downloads also shows again whether the profile has any on this PC.
    private async void RefreshNotifications()
    {
        try
        {
            await Task.WhenAll(Notifications.RefreshAsync(), Requests.RefreshAsync(), WatchParty.RefreshAsync(), LiveTv.RefreshAsync(),
                Apps.RefreshAsync(), RefreshDownloadsAsync(), _issues.GetAsync());
        }
        catch (Exception ex)
        {
            // async void: nothing may escape. Failed reads are already logged; this is anything else.
            _logger.LogError(ex, "The unread notification count could not be shown");
        }
    }

    // The downloads on this PC are read from the disk once: a failure there is only named, since a file system error's
    // message holds the full path, with the Windows user name.
    private async Task RefreshDownloadsAsync()
    {
        try
        {
            await Downloads.RefreshAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Whether to show Downloads could not be read ({Failure})", ex.GetType().Name);
        }
    }

    // The sidebar is there for a signed-in profile. Detail pages get the full width, as on the web: the sidebar
    // shrinks to its icons. The player owns the whole window: no sidebar at all, and the page reaches under the
    // title bar, where the caption buttons float over the video. While the pane is hidden it must stay closed:
    // an open hidden pane still takes its width, empty. The player also puts the pane in minimal mode, where a
    // closed pane takes no width: hidden alone, a pane still closing when the player opened (played right after a
    // detail page came up from the home page) ended its animation as a 48 px strip beside the video.
    private void ShowChrome(AppRoute? route)
    {
        bool isPlayer = route == AppRoute.Player;
        // The settings and the admin area bring their own sidebar, as on the web.
        bool ownSidebar = route is AppRoute.Settings or AppRoute.Admin;
        bool hidesPane = isPlayer || ownSidebar || route == AppRoute.Reader;
        double glow = PageGlow.Opacity(route, Shell.IsSignedIn);
        PageTint.Opacity = glow;
        ShellGlow.Margin = ownSidebar ? new Thickness(SettingsSidebarWidth, 0, 0, 0) : default;
        ShellGlow.Visibility = glow > 0 ? Visibility.Visible : Visibility.Collapsed;
        // A detail page's rail opens over the page (compact mode), not beside it: the page keeps its width.
        _isRail = IsRail(route);
        _railHover.Stop();
        // The way back is the web's: no arrow in the sidebar, a disc at the top left of a page opened from another (a title,
        // a row in full, a collection, the servers); the sidebar's own pages have none, Back (Alt+Left) still leads home.
        // A Watch Party room has none either, as on the web: its status strip starts where the disc would sit, and Leave
        // is its way out.
        _showsPageBack = _navigation.CanGoBack && route is not (null or AppRoute.Player or AppRoute.Settings or AppRoute.Admin or AppRoute.Reader or AppRoute.Home
            or AppRoute.Search or AppRoute.Library or AppRoute.List or AppRoute.Collections or AppRoute.ForYou or AppRoute.Calendar
            or AppRoute.LiveTv or AppRoute.Notifications or AppRoute.Issues or AppRoute.Requests or AppRoute.WatchParty or AppRoute.WatchPartyRoom or AppRoute.Downloads
            or AppRoute.PluginApp or AppRoute.About);
        // Clear of the page's heading, which starts 48 px in: just right of the pane, a little further beside the rail, and
        // near the window's edge where there is no sidebar (signing in).
        bool paneShown = Shell.IsSignedIn && !hidesPane;
        PageBackButton.Margin = new Thickness(
            !paneShown ? 16 : _isRail ? Navigation.CompactPaneLength + 16 : Navigation.OpenPaneLength + 6, 12, 0, 0);
        var mode = hidesPane ? NavigationViewPaneDisplayMode.LeftMinimal
            : _isRail ? NavigationViewPaneDisplayMode.LeftCompact
            : NavigationViewPaneDisplayMode.Left;
        bool visible = Shell.IsSignedIn && !hidesPane;
        // A pane comes back visible before its mode changes: a mode changed while it was hidden (the player) left the
        // rail drawing the open pane's layout, the server's name and labels cut off at its edge. A pane that goes away
        // takes its new mode first. Either way, visibility before IsPaneOpen: a pane that becomes visible opens again.
        // Each is set only when it changes: NavigationView lays itself out again for every mode it is given, the same one
        // too, and that took longer than a page switch's cards.
        if (visible)
        {
            SetPaneVisible(true);
            SetPaneMode(mode);
        }
        else
        {
            SetPaneMode(mode);
            SetPaneVisible(false);
        }
        bool wasOpen = Navigation.IsPaneOpen;
        bool open = Shell.IsSignedIn && !IsRail(route) && route is not (AppRoute.Player or AppRoute.Reader);
        if (wasOpen != open)
        {
            Navigation.IsPaneOpen = open;
        }
        Grid.SetRow(Navigation, isPlayer ? 0 : 1);
        Grid.SetRowSpan(Navigation, isPlayer ? 2 : 1);
        AppTitle.Visibility = isPlayer ? Visibility.Collapsed : Visibility.Visible;
        ShowPaneParts(Navigation.IsPaneOpen);
        // As the web: always there on the admin area's pages, elsewhere only while something is going on.
        Activity.ShowsWhenIdle = route == AppRoute.Admin;
        ShowActivity();
        ShowRemoteIndicator();
    }

    private void SetPaneMode(NavigationViewPaneDisplayMode mode)
    {
        if (Navigation.PaneDisplayMode != mode)
        {
            Navigation.PaneDisplayMode = mode;
        }
    }

    private void SetPaneVisible(bool visible)
    {
        if (Navigation.IsPaneVisible != visible)
        {
            Navigation.IsPaneVisible = visible;
        }
        TitleBarEdge.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
    }

    // A title's page, a person's and a box set's, the web's detail pages: the sidebar narrows to its rail beside them.
    private static bool IsDetail(AppRoute? route) => route is AppRoute.Item or AppRoute.Person or AppRoute.BoxSet;

    // Live TV's guide takes the sidebar's room too, its other view does not.
    private bool IsRail(AppRoute? route) => IsDetail(route) || (route == AppRoute.LiveTv && _roomPage is { WantsRoom: true });

    // The same for a page that is not there yet: Live TV opens as the profile left it.
    private bool IsRailNext(AppRoute route) =>
        IsDetail(route) || (route == AppRoute.LiveTv && _liveTvChoices.Current.View is not Granary.Core.LiveTv.LiveTvView.OnNow);

    private void FollowRoomPage(IWantsRoom? page)
    {
        if (ReferenceEquals(page, _roomPage))
        {
            return;
        }
        if (_roomPage is { } last)
        {
            last.WantsRoomChanged -= OnWantsRoomChanged;
        }
        _roomPage = page;
        if (page is not null)
        {
            page.WantsRoomChanged += OnWantsRoomChanged;
        }
    }

    private void OnWantsRoomChanged(object? sender, EventArgs e)
    {
        if (_navigation.Current == AppRoute.LiveTv)
        {
            ShowChrome(AppRoute.LiveTv);
        }
    }

    // The headers fold their sections in the open pane; in the icon-only rail each is the web's short divider. Set here,
    // not by NavigationView's pane states, which lag behind after the player's minimal mode. LIBRARIES only with libraries.
    private void ShowHeaders() => ShowHeaders(Navigation.IsPaneOpen);

    // Whether a header shows at all (LIBRARIES only with libraries, APPS only with apps) is ShowSections'.
    private void ShowHeaders(bool open)
    {
        foreach (var header in Navigation.MenuItems.OfType<NavigationViewItemHeader>())
        {
            if (header.Content is SidebarSectionHeader section)
            {
                section.IsCompact = !open;
            }
        }
    }

    // The process ends with the window, and the player's stop carries where the viewer left off: the window goes
    // out of sight at once but closes only once the stop is through, or after a few seconds.
    private async void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_closeAfterStops)
        {
            return;
        }
        // Only playback ends: the window closes as it is, full screen or not, which the next title opens in; that choice's
        // save is waited for with the stops.
        if (_player is { } player)
        {
            _stops.Track(player.LeaveWithWindow());
        }
        // So does a Watch Party's socket, with a close the room sees at once rather than a connection that times out.
        _stops.Track(_room.LeaveAsync());
        // And an audio delay changed just before, which would otherwise be saved once it settled, with every profile's saves
        // still on their way.
        _stops.Track(App.Services.GetRequiredService<AudioDelay>().SaveAllNowAsync());
        var stopped = _stops.WhenStoppedAsync(StopBudget);
        if (stopped.IsCompleted)
        {
            return;
        }
        args.Cancel = true;
        _closeAfterStops = true;
        sender.Hide();
        await stopped;
        Close();
    }

    // A playback choice changed just before closing is still written, waited for as briefly as the updates switch is.
    // The save runs on the thread pool and never needs this thread.
    private void WaitForPlaybackChoices()
    {
        var save = App.Services.GetRequiredService<IPlaybackDevicePreferences>().LatestSave;
        if (!save.IsCompleted && !save.Wait(AppUpdatesViewModel.SaveWaitAtExit))
        {
            _logger.LogWarning("This PC's playback choices could not be saved before Granary closed");
        }
    }

    // The server's name or wordmark opens Home, as Home's entry does.
    private void OnBrandClick(object sender, RoutedEventArgs e) => _navigation.ShowSection(AppRoute.Home);

    // A little faded under the pointer, as the web's logo (hover:opacity-85).
    private void OnBrandPointerEntered(object sender, PointerRoutedEventArgs e) => BrandLink.Opacity = 0.85;

    private void OnBrandPointerExited(object sender, PointerRoutedEventArgs e) => BrandLink.Opacity = 1;

    private void OnItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (ReferenceEquals(args.InvokedItemContainer, ProfileItem))
        {
            FlyoutBase.ShowAttachedFlyout(ProfileItem);
            return;
        }
        switch (args.InvokedItemContainer?.Tag)
        {
            case string tag when tag.StartsWith(LibraryTagPrefix, StringComparison.Ordinal):
                _navigation.ShowSection(AppRoute.Library, tag[LibraryTagPrefix.Length..]);
                break;
            case string tag when tag.StartsWith(ListTagPrefix, StringComparison.Ordinal):
                _navigation.ShowSection(AppRoute.List, tag[ListTagPrefix.Length..]);
                break;
            case string tag when tag.StartsWith(AppTagPrefix, StringComparison.Ordinal):
                _navigation.ShowSection(AppRoute.PluginApp, tag[AppTagPrefix.Length..]);
                break;
            case string tag when Enum.TryParse<AppRoute>(tag, out var route)
                && route is AppRoute.Home or AppRoute.Search or AppRoute.Collections or AppRoute.ForYou or AppRoute.Calendar or AppRoute.LiveTv
                    or AppRoute.Notifications or AppRoute.Issues or AppRoute.Requests or AppRoute.WatchParty or AppRoute.Downloads or AppRoute.About:
                _navigation.ShowSection(route);
                break;
            // Settings and Admin open over the page they were opened from, and go back to it.
            case string tag when Enum.TryParse<AppRoute>(tag, out var route):
                _navigation.NavigateTo(route);
                break;
        }
    }

    private void SelectItem(AppRoute route, object? parameter)
    {
        string tag = route switch
        {
            AppRoute.Library => LibraryTagPrefix + parameter,
            AppRoute.List => ListTagPrefix + parameter,
            AppRoute.PluginApp => AppTagPrefix + parameter,
            // A collection opens from the Collections page, which stays picked.
            AppRoute.Collection => nameof(AppRoute.Collections),
            AppRoute.RecommendationSection => nameof(AppRoute.ForYou),
            // A title from TMDB, a Discover row and a studio's titles open from the Requests hub.
            AppRoute.Title or AppRoute.RequestTitles => nameof(AppRoute.Requests),
            // The room opens from the Watch Party hub, which stays picked.
            AppRoute.WatchPartyRoom => nameof(AppRoute.WatchParty),
            // A series' downloads open from the Downloads page, which stays picked.
            AppRoute.DownloadedSeries => nameof(AppRoute.Downloads),
            _ => route.ToString(),
        };
        var item = Navigation.MenuItems.Concat(Navigation.FooterMenuItems).OfType<NavigationViewItem>()
            .FirstOrDefault(i => i.Tag as string == tag);
        // Pages without a sidebar entry (details, "Explore all") select nothing.
        if (!ReferenceEquals(Navigation.SelectedItem, item))
        {
            Navigation.SelectedItem = item;
            ShowSections();
        }
    }

    private void OnBackAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (CloseLayer())
        {
            args.Handled = true;
            return;
        }
        args.Handled = _navigation.CanGoBack;
        _navigation.GoBack();
    }

    private void OnRootPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (e.GetCurrentPoint(Root).Properties.PointerUpdateKind == PointerUpdateKind.XButton1Pressed)
        {
            e.Handled = true;
            GoBackByMouse();
        }
    }

    /// <summary>
    /// The mouse's back button: out of a trailer, else back. Also from the player's cursor shield, which takes a press on
    /// the picture before WinUI does.
    /// </summary>
    public void GoBackByMouse()
    {
        if (!CloseLayer())
        {
            _navigation.GoBack();
        }
    }

    private void OnSearchAccelerator(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args)
    {
        if (Shell.IsSignedIn)
        {
            args.Handled = true;
            _navigation.ShowSection(AppRoute.Search);
        }
    }
}
