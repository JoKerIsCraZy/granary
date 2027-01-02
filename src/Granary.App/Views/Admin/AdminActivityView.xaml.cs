using System.ComponentModel;
using Granary.App.Controls;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Views.Admin;

/// <summary>
/// Admin → Activity. Its clock ticks every second, so a stream's time runs; the view model reads the streams again every
/// ten seconds. A stream's commands are the web's: Terminate beside its menu (asking first, as it cannot be undone), and
/// Pause or Resume, Stop and Message in the menu.
/// </summary>
public sealed partial class AdminActivityView : UserControl
{
    private const int MessageMaxLength = 500;

    // The width of the bitrate bar's track in the markup.
    private const double BitrateBarWidth = 128;

    private readonly DispatcherQueueTimer _clock;

    public AdminActivityView()
    {
        ViewModel = App.Services.GetRequiredService<AdminActivityViewModel>();
        Sidebar = App.Services.GetRequiredService<AdminSidebarViewModel>();
        InitializeComponent();
        FullStreams.ItemsSource = ViewModel.Streams;
        _clock = DispatcherQueue.CreateTimer();
        _clock.Interval = TimeSpan.FromSeconds(1);
        WeakTick.Subscribe(_clock, this, static view => view.OnClockTick());
        ViewModel.PropertyChanged += OnViewModelChanged;
    }

    public AdminActivityViewModel ViewModel { get; }

    /// <summary>The live count beside the title, shared with the admin sidebar.</summary>
    public AdminSidebarViewModel Sidebar { get; }

    // The summary's headings, which the web's CSS shows in capitals: by the rules of the language on screen.
    public string MethodHeading => AppText.Upper(AppText.Get("web.admin.activity.summary.methodHeading"));

    public string NodeHeading => AppText.Upper(AppText.Get("web.admin.activity.summary.byNode"));

    // Granary's own: the web follows its streams live, Granary reads them again every ten seconds.
    public string AutoRefreshHeading => AppText.Upper(AppText.Get("granary.admin.activity.autoRefresh"));

    public string AutoRefreshEvery => AppText.Get("granary.admin.activity.autoRefreshEvery", ("seconds", (int)AdminActivityViewModel.RefreshEvery.TotalSeconds));

    /// <summary>Shows the streams and starts the clock.</summary>
    public async Task ActivateAsync()
    {
        StartLive();
        _clock.Start();
        try
        {
            await ViewModel.ActivateAsync();
        }
        catch (Exception ex)
        {
            Log(ex, "The activity could not be shown");
        }
    }

    /// <summary>The page left or showed another of its pages.</summary>
    public void Deactivate()
    {
        StopLive();
        _clock.Stop();
        ViewModel.Deactivate();
    }

    /// <summary>
    /// Looks up an address, as the web's link from a stream's address does (runIPLookup in <c>pages/AdminActivity.tsx</c>):
    /// the IP lookup opens and scrolls into view.
    /// </summary>
    public Task LookUpAsync(string ip)
    {
        var lookup = ViewModel.LookUpAddressAsync(ip);
        if (ViewModel.IsIpLookupOpen)
        {
            // The web's scrollIntoView with block "nearest": the least scroll that shows the card.
            IpLookupCard.StartBringIntoView(new BringIntoViewOptions { AnimationDesired = true });
        }
        return lookup;
    }

    public static InfoBarSeverity NoticeSeverity(bool isError) => isError ? InfoBarSeverity.Error : InfoBarSeverity.Success;

    public static Brush MessageBrush(bool failed) =>
        failed ? new SolidColorBrush(Windows.UI.Color.FromArgb(0xFF, 0xEF, 0x44, 0x44)) : (Brush)Application.Current.Resources["SiloMutedBrush"];

    public static double DimmedOpacity(bool isDimmed) => isDimmed ? 0.3 : 1;

    // "Direct Play 2", as the web's filter names it, and that it filters while it does.
    public static string ShareName(string label, int count, bool isSelected)
    {
        string share = AppText.Get("web.admin.activity.summary.methodFilter", ("method", label), ("count", count));
        return isSelected ? AppText.Get("granary.admin.activity.filtering", ("share", share)) : share;
    }

    public static Visibility NotLoading(bool isLoading, bool hasError) => isLoading || hasError ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>A converted stream's line in the text colour, an untouched one's muted, as the web's ConversionLine.</summary>
    public static Brush ConversionBrush(bool isConverted) =>
        (Brush)Application.Current.Resources[isConverted ? "SiloForegroundBrush" : "SiloMutedBrush"];

    // The web says which line is which to a screen reader only (its sr-only Video and Audio): the icon is not read.
    public static string VideoName(string line) => $"{AppText.Get("web.admin.activity.row.video")}: {line}";

    public static string AudioName(string line) => $"{AppText.Get("web.admin.activity.row.audio")}: {line}";

    /// <summary>The bitrate bar's fill: the delivered share of the source, along the web's 128 px track (max-w-32).</summary>
    public static double BitrateFill(double share) => Math.Clamp(share, 0, 1) * BitrateBarWidth;

    /// <summary>The fill in the web's warning colour while a transcode encodes to a limit, in its success colour otherwise.</summary>
    public static Brush BitrateBarBrush(bool isLimited) =>
        (Brush)Application.Current.Resources[isLimited ? "SiloWarningBrush" : "SiloSuccessBrush"];

    public static string AddressLine(string ip, string location) => location.Length > 0 ? $"{ip} ({location})" : ip;

    public static double Percent(double progress) => progress * 100;

    /// <summary>The play mark beside a stream's position, and the pause mark in the web's warning colour.</summary>
    public static Brush StateBrush(bool isPaused) =>
        (Brush)Application.Current.Resources[isPaused ? "SiloWarningBrush" : "SiloForegroundBrush"];

    public static string PauseGlyph(bool isPaused) => isPaused ? "\uE768" : "\uE769";

    /// <summary>The page leaves for good: its bindings let go of the shared admin sidebar.</summary>
    public void Release() => Bindings.StopTracking();

    // async void: nothing may escape a timer's handler.
    private async void OnClockTick()
    {
        try
        {
            await ViewModel.TickAsync();
        }
        catch (Exception ex)
        {
            Log(ex, "The activity could not be read again");
        }
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_events is not null)
        {
            if (e.PropertyName == nameof(AdminActivityViewModel.LiveSummary))
            {
                UpdateLayoutChoice();
            }
            if (e.PropertyName == nameof(AdminActivityViewModel.IsIpLookupOpen))
            {
                IpLookupCard.Visibility = ViewModel.IsIpLookupOpen ? Visibility.Visible : Visibility.Collapsed;
            }
        }
        if (e.PropertyName == nameof(AdminActivityViewModel.Methods) && _events is null)
        {
            ShowMethodBar();
        }
    }

    // The share of each method as one bar, in the web's order and colours.
    private void ShowMethodBar()
    {
        MethodBar.Children.Clear();
        MethodBar.ColumnDefinitions.Clear();
        foreach (var share in ViewModel.Methods)
        {
            MethodBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share.Count, GridUnitType.Star) });
            var part = new Border { Background = AdminDashboardView.MethodBrush(share.Method) };
            ToolTipService.SetToolTip(part, AppText.Get("web.admin.activity.summary.methodSegment", ("method", share.Label), ("count", share.Count)));
            Grid.SetColumn(part, MethodBar.ColumnDefinitions.Count - 1);
            MethodBar.Children.Add(part);
        }
    }

    private void OnNoticeClosed(InfoBar sender, object args) => ViewModel.DismissNoticeCommand.Execute(null);

    private void OnIpKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter && ViewModel.LookupCommand.CanExecute(null))
        {
            e.Handled = true;
            ViewModel.LookupCommand.Execute(null);
        }
    }

    private void OnMethodClick(object sender, RoutedEventArgs e) =>
        ViewModel.ToggleMethodCommand.Execute((sender as FrameworkElement)?.Tag as AdminMethodShare);

    private void OnNodeClick(object sender, RoutedEventArgs e) =>
        ViewModel.ToggleNodeCommand.Execute((sender as FrameworkElement)?.Tag as AdminNodeShare);

    private void OnTitleClick(object sender, RoutedEventArgs e) => ViewModel.OpenTitleCommand.Execute((sender as FrameworkElement)?.Tag as string);

    private void OnPauseClick(object sender, RoutedEventArgs e) => ViewModel.TogglePauseCommand.Execute(RowOf(sender));

    private void OnStopClick(object sender, RoutedEventArgs e) => ViewModel.StopCommand.Execute(RowOf(sender));

    private async void OnLookupAddressClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is string { Length: > 0 } ip)
        {
            await Guard(() => LookUpAsync(ip), "An address could not be looked up");
        }
    }

    // Terminate revokes the session's playback for good: it asks first.
    private async void OnTerminateClick(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is not { } row)
        {
            return;
        }
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = AppText.Get("granary.admin.activity.terminateTitle"),
            Content = AppText.Get("granary.admin.activity.terminateBody", ("username", row.Username), ("title", row.Title)),
            PrimaryButtonText = AppText.Get("web.admin.sessions.playback.action.terminate"),
            CloseButtonText = AppText.Get("common.cancel"),
            DefaultButton = ContentDialogButton.Close,
        };
        await Guard(async () =>
        {
            if (await dialog.ShowLocalizedAsync() == ContentDialogResult.Primary)
            {
                await ViewModel.TerminateCommand.ExecuteAsync(row);
            }
        }, "A session could not be terminated");
    }

    // The web's Send Message dialog: a text the player shows.
    private async void OnMessageClick(object sender, RoutedEventArgs e)
    {
        if (RowOf(sender) is not { CanControl: true } row)
        {
            return;
        }
        var text = new TextBox
        {
            PlaceholderText = AppText.Get("web.admin.sessions.playback.messageDialog.placeholder"),
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MaxLength = MessageMaxLength,
            MinHeight = 96,
        };
        AutomationProperties.SetName(text, AppText.Get("granary.admin.activity.messageName"));
        var content = new StackPanel { Spacing = 12 };
        content.Children.Add(new TextBlock
        {
            Text = AppText.Get("web.admin.sessions.playback.messageDialog.description", ("name", row.Username)),
            TextWrapping = TextWrapping.Wrap,
        });
        content.Children.Add(text);
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = AppText.Get("web.admin.sessions.playback.messageDialog.title"),
            Content = content,
            PrimaryButtonText = AppText.Get("web.admin.sessions.playback.messageDialog.send"),
            CloseButtonText = AppText.Get("common.cancel"),
            DefaultButton = ContentDialogButton.Primary,
            // Nothing to send until there is text: the dialog stays open with what was typed.
            IsPrimaryButtonEnabled = false,
        };
        text.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = text.Text.Trim().Length > 0;
        await Guard(async () =>
        {
            if (await dialog.ShowLocalizedAsync() == ContentDialogResult.Primary)
            {
                await ViewModel.SendMessageAsync(row, text.Text);
            }
        }, "A message could not be sent");
    }

    private static AdminSessionRow? RowOf(object sender) => (sender as FrameworkElement)?.Tag as AdminSessionRow;

    private static async Task Guard(Func<Task> action, string message)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            Log(ex, message);
        }
    }

    private static void Log(Exception ex, string message) =>
        App.Services.GetRequiredService<ILogger<AdminActivityView>>().LogError(ex, "{Message}", message);
}
