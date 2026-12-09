using System.ComponentModel;
using System.Diagnostics;
using Granary.App.Controls;
using Granary.Core;
using Granary.Core.Downloads;
using Granary.Core.Texts;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Downloads;
using Granary.Core.ViewModels.Settings;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Views.Settings;

/// <summary>
/// Settings → Playback; it reads the profile's values when it is shown. Edit asks the page for the mpv.conf editor, and the
/// page disposes it as it leaves.
/// </summary>
public sealed partial class PlaybackSettingsView : UserControl, IDisposable
{
    public PlaybackSettingsView()
    {
        ViewModel = ActivatorUtilities.CreateInstance<PlaybackSettingsViewModel>(App.Services);
        Mpv = ActivatorUtilities.CreateInstance<MpvSettingsViewModel>(App.Services);
        AudioDelay = ActivatorUtilities.CreateInstance<AudioDelaySettingsViewModel>(App.Services);
        PlayerButtons = ActivatorUtilities.CreateInstance<PlayerButtonsSettingsViewModel>(App.Services);
        InitializeComponent();
        // Once: the page keeps the view, and coming back to it must not overwrite what is shown.
        Loaded += OnFirstLoaded;
        // The phone remote's row follows the receiver only while the view shows; an open Connect a Phone closes with it.
        Loaded += (_, _) => PhoneRemote?.Attach();
        Unloaded += (_, _) => PhoneRemote?.Detach();
    }

    /// <summary>"Control Granary from your phone" and Connect a Phone; null where the view model was made without it.</summary>
    public PhoneRemoteViewModel? PhoneRemote => ViewModel.PhoneRemote;

    public bool HasPhoneRemote => ViewModel.PhoneRemote is not null;

    public string PhoneRemoteDescription => PhoneRemoteViewModel.RowDescription;

    public string ConnectAPhoneText => PhoneRemoteViewModel.ConnectAPhoneText;

    private async void OnFirstLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnFirstLoaded;
        await SettingsViewLoad.RunAsync(_ => Task.WhenAll(ViewModel.LoadAsync(), Mpv.LoadPresetsAsync(), AudioDelay.LoadAsync()));
    }

    public PlaybackSettingsViewModel ViewModel { get; }

    /// <summary>What Granary's mpv.conf editor changed, and the presets.</summary>
    public MpvSettingsViewModel Mpv { get; }

    /// <summary>This device's audio sync offset, under Sound.</summary>
    public AudioDelaySettingsViewModel AudioDelay { get; }

    /// <summary>The player's buttons for this profile on this PC, under Player buttons.</summary>
    public PlayerButtonsSettingsViewModel PlayerButtons { get; }

    /// <summary>Edit was pressed: the page shows the mpv.conf editor in this view's place.</summary>
    public event EventHandler? EditMpvConfigRequested;

    public void Dispose()
    {
        ViewModel.Dispose();
        Mpv.Dispose();
        AudioDelay.Dispose();
        PlayerButtons.Dispose();
    }

    /// <summary>Back from the editor: focus returns to Edit, once the view is in the page again.</summary>
    public void FocusEditMpvConfig(FocusState state)
    {
        if (EditMpvConfigButton.IsLoaded)
        {
            EditMpvConfigButton.Focus(state);
            return;
        }
        void OnLoaded(object sender, RoutedEventArgs e)
        {
            EditMpvConfigButton.Loaded -= OnLoaded;
            EditMpvConfigButton.Focus(state);
        }
        EditMpvConfigButton.Loaded += OnLoaded;
    }

    private void OnEditMpvConfigClick(object sender, RoutedEventArgs e) => EditMpvConfigRequested?.Invoke(this, EventArgs.Empty);

    // Connect a Phone, in a dialog over the window. The code is read while it is open, and goes when it closes; the dialog
    // closes by itself when the row closes the panel (the receiver stopped listening, the switch went off, the view left).
    private async void OnConnectAPhoneClick(object sender, RoutedEventArgs e)
    {
        if (PhoneRemote is not { CanConnectAPhone: true } remote || XamlRoot is null || remote.IsPanelOpen)
        {
            return;
        }
        var panel = new ConnectPhonePanel(remote);
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
            Title = PhoneRemoteViewModel.ConnectAPhoneText,
            Content = panel,
            CloseButtonText = PhoneRemoteViewModel.DoneText,
            DefaultButton = ContentDialogButton.Close,
        };
        void OnPanelChanged(object? s, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(PhoneRemoteViewModel.IsPanelOpen) && !remote.IsPanelOpen)
            {
                dialog.Hide();
            }
        }
        remote.OpenPanelCommand.Execute(null);
        remote.PropertyChanged += OnPanelChanged;
        try
        {
            await dialog.ShowAsync();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            // Another dialog is open: the panel stays shut.
            App.Services.GetRequiredService<ILogger<PlaybackSettingsView>>().LogWarning("Connect a Phone could not open ({Error})", ex.GetType().Name);
        }
        finally
        {
            remote.PropertyChanged -= OnPanelChanged;
            remote.ClosePanelCommand.Execute(null);
            panel.Close();
        }
    }

    // The row moves at once; the keyboard goes with it, on the button pressed, or on the other one once the row has come to
    // the end, so a remote can go on moving it.
    private void OnMovePlayerButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: PlayerButtonRowViewModel row, Tag: string direction } button)
        {
            return;
        }
        var state = button.FocusState == FocusState.Keyboard ? FocusState.Keyboard : FocusState.Programmatic;
        bool up = direction == "up";
        (up ? row.MoveUpCommand : row.MoveDownCommand).Execute(null);
        PlayerButtonRows.UpdateLayout();
        bool samePlace = up ? row.CanMoveUp : row.CanMoveDown;
        string target = samePlace == up ? "up" : "down";
        if (PlayerButtonRows.ContainerFromItem(row) is DependencyObject container
            && Find<Button>(container, candidate => candidate.Tag as string == target) is { } next)
        {
            next.Focus(state);
        }
    }

    // Reset goes once it is done: the keyboard goes on to the first button's switch.
    private void OnResetPlayerButtonsClick(object sender, RoutedEventArgs e)
    {
        var state = ResetPlayerButtonsButton.FocusState == FocusState.Keyboard ? FocusState.Keyboard : FocusState.Programmatic;
        PlayerButtons.ResetCommand.Execute(null);
        PlayerButtonRows.UpdateLayout();
        if (PlayerButtonRows.ContainerFromIndex(0) is DependencyObject first && Find<ToggleSwitch>(first, _ => true) is { } toggle)
        {
            toggle.Focus(state);
        }
    }

    private static T? Find<T>(DependencyObject element, Func<T, bool> matches)
        where T : DependencyObject
    {
        if (element is T found && matches(found))
        {
            return found;
        }
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
        {
            if (Find(VisualTreeHelper.GetChild(element, i), matches) is { } inside)
            {
                return inside;
            }
        }
        return null;
    }

    // The name first, in a question of its own; what it is saved under shows as it is typed. Enter saves, as the default.
    private async void OnSavePresetClick(object sender, RoutedEventArgs e)
    {
        if (XamlRoot is null)
        {
            return;
        }
        var name = new TextBox { PlaceholderText = AppText.Get("granary.settings.mpv.presetName.placeholder"), MaxLength = 120, IsSpellCheckEnabled = false };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(name, AppText.Get("granary.settings.mpv.presetName.name"));
        var note = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)Application.Current.Resources["SiloMutedBrush"] };
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
            Title = AppText.Get("granary.settings.mpv.presetName.title"),
            Content = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    new TextBlock { Text = AppText.Get("granary.settings.mpv.presetName.body"), TextWrapping = TextWrapping.Wrap },
                    name,
                    note,
                },
            },
            PrimaryButtonText = AppText.Get("common.save"),
            CloseButtonText = AppText.Get("common.cancel"),
            DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = false,
        };
        name.TextChanged += (_, _) =>
        {
            note.Text = name.Text.Length == 0 ? "" : MpvSettingsViewModel.PresetNameNote(name.Text);
            dialog.IsPrimaryButtonEnabled = MpvSettingsViewModel.CanSavePresetAs(name.Text);
        };
        dialog.Opened += (_, _) => name.Focus(FocusState.Keyboard);
        await RunAsync(async () =>
        {
            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            {
                await Mpv.SavePresetAsync(name.Text);
            }
        });
    }

    private async void OnLoadPresetClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: MpvPresetRow preset })
        {
            await RunAsync(() => Mpv.LoadPresetAsync(preset));
        }
    }

    // Unload hides once it is done: focus goes on to Save as preset, as after a delete.
    private async void OnUnloadPresetClick(object sender, RoutedEventArgs e)
    {
        var state = UnloadPresetButton.FocusState == FocusState.Keyboard ? FocusState.Keyboard : FocusState.Programmatic;
        await RunAsync(Mpv.UnloadPresetAsync);
        if (!Mpv.HasActivePreset)
        {
            SavePresetButton.Focus(state);
        }
    }

    // The row goes with its preset: focus stays in the presets, on Save as preset, not on whatever lies below.
    private async void OnDeletePresetClick(object sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: MpvPresetRow preset } button)
        {
            var state = button.FocusState == FocusState.Keyboard ? FocusState.Keyboard : FocusState.Programmatic;
            await RunAsync(() => Mpv.DeletePresetAsync(preset));
            if (!Mpv.Presets.Contains(preset))
            {
                SavePresetButton.Focus(state);
            }
        }
    }

    // async void handlers: a question that could not open, say, must not close the app.
    private static async Task RunAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            App.Services.GetRequiredService<ILogger<PlaybackSettingsView>>().LogWarning("A preset action failed: {Error}", ex.GetType().Name);
        }
    }
}

/// <summary>Settings → Language &amp; Subtitles; it reads the profile's values when it is shown.</summary>
public sealed partial class LanguageSettingsView : UserControl
{
    public LanguageSettingsView()
    {
        ViewModel = ActivatorUtilities.CreateInstance<LanguageSettingsViewModel>(App.Services);
        InitializeComponent();
        Loaded += OnFirstLoaded;
    }

    private async void OnFirstLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnFirstLoaded;
        await SettingsViewLoad.RunAsync(ViewModel.LoadAsync);
    }

    public LanguageSettingsViewModel ViewModel { get; }

    // The palette is the one of the list the swatch is in (its Tag).
    private void OnSwatchClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string hex } swatch)
        {
            return;
        }
        DependencyObject? parent = swatch;
        while (parent is not null and not ItemsControl)
        {
            parent = VisualTreeHelper.GetParent(parent);
        }
        switch ((parent as ItemsControl)?.Tag as string)
        {
            case "font":
                ViewModel.Look.PickFontColor(hex);
                break;
            case "outline":
                ViewModel.Look.PickOutlineColor(hex);
                break;
            case "background":
                ViewModel.Look.PickBackgroundColor(hex);
                break;
        }
    }
}

/// <summary>
/// Settings → Navigation &amp; Cards; it reads the profile's poster settings and badges when it is shown, and lets go of them,
/// of the title preview, of the activity indicator's switch, of the game controller's and of the sidebar as the page leaves.
/// </summary>
public sealed partial class InterfaceSettingsView : UserControl, IDisposable
{
    public InterfaceSettingsView()
    {
        Posters = ActivatorUtilities.CreateInstance<PosterSettingsViewModel>(App.Services);
        ViewModel = ActivatorUtilities.CreateInstance<BadgeSettingsViewModel>(App.Services);
        Sidebar = ActivatorUtilities.CreateInstance<SidebarSettingsViewModel>(App.Services);
        TitlePreview = ActivatorUtilities.CreateInstance<TitlePreviewSettingsViewModel>(App.Services);
        ActivityIndicator = ActivatorUtilities.CreateInstance<ActivityIndicatorSettingsViewModel>(App.Services);
        Controller = ActivatorUtilities.CreateInstance<ControllerSettingsViewModel>(App.Services);
        InitializeComponent();
        Loaded += OnFirstLoaded;
    }

    public PosterSettingsViewModel Posters { get; }

    public BadgeSettingsViewModel ViewModel { get; }

    public SidebarSettingsViewModel Sidebar { get; }

    /// <summary>
    /// The title preview at the top of Home, For You and Discover and the hero's size: Granary's own switch and choice, for
    /// this profile on this PC.
    /// </summary>
    public TitlePreviewSettingsViewModel TitlePreview { get; }

    /// <summary>The administrator's activity indicator, on or off: Granary's own switch, for this profile on this PC.</summary>
    public ActivityIndicatorSettingsViewModel ActivityIndicator { get; }

    /// <summary>Game controllers, on or off: Granary's own switch, for this PC, off by default.</summary>
    public ControllerSettingsViewModel Controller { get; }

    public void Dispose()
    {
        Posters.Dispose();
        ViewModel.Dispose();
        Sidebar.Dispose();
        TitlePreview.Dispose();
        ActivityIndicator.Dispose();
        Controller.Dispose();
    }

    private async void OnFirstLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnFirstLoaded;
        await SettingsViewLoad.RunAsync(_ => Task.WhenAll(Posters.LoadAsync(), ViewModel.LoadAsync()));
    }

    // Reset clears every badge choice of the profile, so it asks first, as the web does.
    private async void OnResetBadgesClick(object sender, RoutedEventArgs e)
    {
        if (XamlRoot is null)
        {
            return;
        }
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
            Title = BadgeSettingsViewModel.ResetTitle,
            Content = BadgeSettingsViewModel.ResetText,
            PrimaryButtonText = BadgeSettingsViewModel.ResetLabel,
            CloseButtonText = AppText.Get("common.cancel"),
            DefaultButton = ContentDialogButton.Close,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.ResetCommand.ExecuteAsync(null);
        }
    }
}

/// <summary>
/// Settings → Title Pages; it reads the profile's spoiler switches when it is shown, and lets go of them as the page leaves.
/// Its last group, Titles from TMDB, is this PC's: whether a TMDB token is saved, read apart from the profile's settings.
/// </summary>
public sealed partial class TitlePagesSettingsView : UserControl, IDisposable
{
    private static readonly Brush FailedBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(0xFF, 0xEF, 0x44, 0x44));

    public TitlePagesSettingsView()
    {
        ViewModel = ActivatorUtilities.CreateInstance<TitlePagesSettingsViewModel>(App.Services);
        Tmdb = ActivatorUtilities.CreateInstance<TmdbKeySettingsViewModel>(App.Services);
        InitializeComponent();
        Tmdb.PropertyChanged += OnTmdbChanged;
        Loaded += OnFirstLoaded;
    }

    public TitlePagesSettingsViewModel ViewModel { get; }

    /// <summary>The Titles from TMDB group.</summary>
    public TmdbKeySettingsViewModel Tmdb { get; }

    public void Dispose()
    {
        Tmdb.PropertyChanged -= OnTmdbChanged;
        // A token still being checked with TMDB is not stored once the page went: it could come over one removed since.
        Tmdb.SaveCommand.Cancel();
        Tmdb.RemoveCommand.Cancel();
        ViewModel.Dispose();
    }

    public Brush NoticeBrush(bool isError) => isError ? FailedBrush : (Brush)Application.Current.Resources["SiloMutedBrush"];

    private async void OnFirstLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnFirstLoaded;
        // Each by itself: the profile's settings failing to load does not hide whether a token is saved.
        await SettingsViewLoad.RunAsync(_ => Tmdb.LoadAsync());
        await SettingsViewLoad.RunAsync(_ => ViewModel.LoadAsync());
    }

    // A PasswordBox's text does not bind: what is typed goes to the view model, and a saved token leaves the box.
    private void OnTmdbTokenChanged(object sender, RoutedEventArgs e)
    {
        if (Tmdb.Entry != TmdbTokenBox.Password)
        {
            Tmdb.Entry = TmdbTokenBox.Password;
        }
    }

    private void OnTmdbChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TmdbKeySettingsViewModel.Entry) && TmdbTokenBox.Password != Tmdb.Entry)
        {
            TmdbTokenBox.Password = Tmdb.Entry;
        }
    }
}

/// <summary>
/// Settings → Accessibility; it reads the profile's app language and date and time formats again each time it is shown,
/// coming back from another settings page too, as another device may have changed them, and lets go of them as the page
/// leaves.
/// </summary>
public sealed partial class AccessibilitySettingsView : UserControl, IDisposable
{
    public AccessibilitySettingsView()
    {
        ViewModel = ActivatorUtilities.CreateInstance<AccessibilitySettingsViewModel>(App.Services);
        DateTime = ActivatorUtilities.CreateInstance<DateTimeFormatSettingsViewModel>(App.Services);
        InitializeComponent();
        // Every time: the settings page keeps the view while it is open. A newer read drops an older one, and none puts back
        // a language over a choice (AppLanguageSetting).
        Loaded += OnLoaded;
    }

    public AccessibilitySettingsViewModel ViewModel { get; }

    /// <summary>The Date &amp; time group.</summary>
    public DateTimeFormatSettingsViewModel DateTime { get; }

    public void Dispose()
    {
        Loaded -= OnLoaded;
        ViewModel.Dispose();
        DateTime.Dispose();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e) =>
        await SettingsViewLoad.RunAsync(_ => Task.WhenAll(ViewModel.LoadAsync(), DateTime.LoadAsync()));
}

/// <summary>Settings → Servers; the page disposes it as it leaves, so the list stops following the servers.</summary>
public sealed partial class ServersSettingsView : UserControl, IDisposable
{
    public ServersSettingsView()
    {
        // Created outside the container: the root provider would keep every disposable transient alive.
        ViewModel = ActivatorUtilities.CreateInstance<ServersViewModel>(App.Services);
        InitializeComponent();
    }

    public ServersViewModel ViewModel { get; }

    public void Dispose() => ViewModel.Dispose();

    private async void OnSwitchClick(object sender, RoutedEventArgs e)
    {
        if (ServerDialogs.ItemOf(sender) is { } server)
        {
            await ViewModel.SwitchCommand.ExecuteAsync(server);
        }
    }

    private async void OnSignOutClick(object sender, RoutedEventArgs e)
    {
        if (ServerDialogs.ItemOf(sender) is { } server)
        {
            await ViewModel.SignOutCommand.ExecuteAsync(server);
        }
    }

    private async void OnRemoveClick(object sender, RoutedEventArgs e)
    {
        if (ServerDialogs.ItemOf(sender) is { } server && await ServerDialogs.ConfirmRemoveAsync(XamlRoot, server))
        {
            await ViewModel.RemoveCommand.ExecuteAsync(server);
        }
    }
}

/// <summary>
/// Settings → Downloads, this PC's own: the folder new downloads go to, downloads on metered connections and the quality the
/// download dialog starts on. It reads what the server offers the profile once it is shown, for the quality labels.
/// </summary>
public sealed partial class DownloadsSettingsView : UserControl
{
    public DownloadsSettingsView()
    {
        ViewModel = ActivatorUtilities.CreateInstance<DownloadSettingsViewModel>(App.Services);
        InitializeComponent();
        // Once: the page keeps the view.
        Loaded += OnFirstLoaded;
        // Storage follows the downloads only while the view shows: the downloads live as long as the app.
        Loaded += (_, _) => ViewModel.Attach();
        Unloaded += (_, _) => ViewModel.Detach();
    }

    public DownloadSettingsViewModel ViewModel { get; }

    // A file error reading the downloads names the folder, the Windows user's name in it: only its kind goes into the log.
    private async void OnFirstLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnFirstLoaded;
        await SettingsViewLoad.RunAsync(async cancellationToken =>
        {
            try
            {
                await ViewModel.LoadAsync(cancellationToken);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                App.Services.GetRequiredService<ILogger<DownloadsSettingsView>>()
                    .LogWarning("Settings → Downloads could not read this PC's downloads ({Failure})", ex.GetType().Name);
            }
        });
    }
}

/// <summary>
/// Settings → Devices; it reads the account's sign-ins and the profile's devices when it is shown, and the page disposes it
/// as it leaves, so it stops following the server and profile in use.
/// </summary>
public sealed partial class DevicesSettingsView : UserControl, IDisposable
{
    private static readonly SolidColorBrush ActiveBrush = new(Windows.UI.Color.FromArgb(0xFF, 0x34, 0xD3, 0x99));

    public DevicesSettingsView()
    {
        ViewModel = ActivatorUtilities.CreateInstance<DevicesViewModel>(App.Services);
        InitializeComponent();
        // Once: the page keeps the view, and Refresh reads the lists again.
        Loaded += OnFirstLoaded;
    }

    public DevicesViewModel ViewModel { get; }

    public void Dispose() => ViewModel.Dispose();

    // Static because x:Bind function bindings in the templates call them on the type.
    public static string SessionGlyph(SessionDeviceKind kind) => kind switch
    {
        SessionDeviceKind.Tv => "",
        SessionDeviceKind.Phone => "",
        SessionDeviceKind.Desktop => "",
        _ => "",
    };

    /// <summary>The icon of a device by its kind: TV, Tablet, Mobile, Desktop or Other.</summary>
    public static string DeviceGlyph(string kind) => kind switch
    {
        "TV" => "",
        "Tablet" => "",
        "Mobile" => "",
        "Desktop" => "",
        _ => "",
    };

    public static string Chevron(bool expanded) => expanded ? "" : "";

    /// <summary>"Active now" in green, as the web shows a sign-in seen in the last two minutes.</summary>
    public static Brush SeenBrush(bool activeNow) => activeNow ? ActiveBrush : (Brush)Application.Current.Resources["SiloMutedBrush"];

    // A group's name in capitals by the language on screen's rules, as the web's CSS shows it.
    public static string Upper(string text) => AppText.Upper(text);

    private async void OnFirstLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnFirstLoaded;
        await SettingsViewLoad.RunAsync(ViewModel.LoadAsync);
    }

    // "Last seen 3 hr ago · Signed in …" as the web's message has it: the part it marks as the status in green while the
    // sign-in is active, wherever the language puts it.
    private void OnSessionStatusContextChanged(FrameworkElement sender, DataContextChangedEventArgs args)
    {
        if (sender is not TextBlock text || args.NewValue is not SignedInSessionRow row)
        {
            return;
        }
        text.Inlines.Clear();
        var seen = SeenBrush(row.IsActiveNow);
        foreach (var part in row.StatusRuns)
        {
            var run = new Run { Text = part.Text };
            if (part.Tags.Contains("status"))
            {
                run.Foreground = seen;
            }
            text.Inlines.Add(run);
        }
    }

    private async void OnSignOutClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: SignedInSessionRow row })
        {
            await RunAsync(() => ViewModel.SignOutSessionCommand.ExecuteAsync(row));
        }
    }

    private async void OnSaveRenameClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: UserDeviceRow row })
        {
            await RunAsync(() => ViewModel.SaveRenameCommand.ExecuteAsync(row));
        }
    }

    private async void OnUseProfileSettingsClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: UserDeviceRow row })
        {
            await RunAsync(() => ViewModel.UseProfileSettingsCommand.ExecuteAsync(row));
        }
    }

    private async void OnForgetClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: UserDeviceRow row })
        {
            await RunAsync(() => ViewModel.ForgetCommand.ExecuteAsync(row));
        }
    }

    // The commands catch the server's failures; this keeps anything else, such as a question that could not open, from
    // closing the app.
    private static async Task RunAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            App.Services.GetRequiredService<ILogger<DevicesSettingsView>>().LogWarning("A device action failed: {Error}", ex.GetType().Name);
        }
    }
}

/// <summary>Settings → About; the page detaches it as it leaves, so the app's updates let go of it.</summary>
public sealed partial class AboutSettingsView : UserControl, IDisposable
{
    public AboutSettingsView()
    {
        ViewModel = ActivatorUtilities.CreateInstance<AboutViewModel>(App.Services);
        InitializeComponent();
    }

    public AboutViewModel ViewModel { get; }

    public void Dispose() => ViewModel.Detach();

    private void OnViewLicenseClick(object sender, RoutedEventArgs e) => OpenText(ViewModel.LicensePath);

    private void OnViewExceptionClick(object sender, RoutedEventArgs e) => OpenText(ViewModel.ExceptionPath);

    private void OnViewNoticesClick(object sender, RoutedEventArgs e) => OpenText(ViewModel.NoticesPath);

    private void OnOpenDataClick(object sender, RoutedEventArgs e) => OpenFolder(ViewModel.DataDirectory);

    // The logs folder is made with the first log line; before that, its parent.
    private void OnOpenLogsClick(object sender, RoutedEventArgs e) =>
        OpenFolder(Directory.Exists(ViewModel.LogsDirectory) ? ViewModel.LogsDirectory : ViewModel.DataDirectory);

    // Notepad: the licence has no extension, and Windows knows no app for .md by default. A missing file is not offered to
    // be made, nor a missing folder swapped for Documents.
    private static void OpenText(string path)
    {
        if (File.Exists(path))
        {
            Start(WindowsPrograms.Notepad, path);
        }
        else
        {
            Logger().LogWarning("{File} is missing next to Granary", Path.GetFileName(path));
        }
    }

    private static void OpenFolder(string path)
    {
        if (Directory.Exists(path))
        {
            Start(WindowsPrograms.Explorer, path);
        }
        else
        {
            Logger().LogWarning("Granary's folder {Folder} does not exist yet", path);
        }
    }

    private static ILogger Logger() => App.Services.GetRequiredService<ILoggerFactory>().CreateLogger<AboutSettingsView>();

    private static void Start(string program, string path)
    {
        try
        {
            var start = new ProcessStartInfo(program) { UseShellExecute = false };
            start.ArgumentList.Add(path);
            using var process = Process.Start(start);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            Logger().LogWarning(ex, "Could not open {Program}", program);
        }
    }
}

/// <summary>What the servers list and Settings → Servers share: the server a control stands for, and the question before removing one.</summary>
internal static class ServerDialogs
{
    public static ServerItemViewModel? ItemOf(object sender) => sender switch
    {
        FrameworkElement { Tag: ServerItemViewModel tagged } => tagged,
        FrameworkElement { DataContext: ServerItemViewModel context } => context,
        _ => null,
    };

    /// <summary>
    /// "Remove NAS?": Granary signs out and forgets the server, and its downloads on this PC, of every account there, go with
    /// it, which the question says with their count and size as far as they could be read in time.
    /// </summary>
    public static async Task<bool> ConfirmRemoveAsync(XamlRoot? root, ServerItemViewModel server)
    {
        if (root is null)
        {
            return false;
        }
        string message = AppText.Get("granary.servers.removeDialog.body");
        if (await DownloadsNoteAsync(server.Id) is { } note)
        {
            message += Environment.NewLine + Environment.NewLine + note;
        }
        var dialog = new ContentDialog
        {
            XamlRoot = root,
            Style = (Style)Application.Current.Resources["DefaultContentDialogStyle"],
            Title = AppText.Get("granary.servers.removeDialog.title", ("name", server.Name)),
            Content = message,
            PrimaryButtonText = AppText.Get("granary.servers.removeDialog.confirm"),
            CloseButtonText = AppText.Get("common.cancel"),
            DefaultButton = ContentDialogButton.Close,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    // "2 downloads (3.0 GB) on this PC are deleted with it.", and how many titles' progress is not on the server yet; null for
    // none. The removal takes them whatever the read gave, so a read that failed says they go without a count.
    private static async Task<string?> DownloadsNoteAsync(string serverId)
    {
        if (App.Services.GetService<DownloadSignOut>() is not { } downloads)
        {
            return null;
        }
        try
        {
            return await downloads.RemoveNoteAsync(serverId, CancellationToken.None);
        }
        catch (Exception ex)
        {
            App.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(ServerDialogs))
                .LogWarning("The downloads of a server to remove could not be read ({Failure})", ex.GetType().Name);
            return DownloadSignOut.Note(new DownloadSummary(null, null));
        }
    }
}

/// <summary>A settings view's first read: the page says what went wrong itself, and nothing escapes the event handler.</summary>
internal static class SettingsViewLoad
{
    public static async Task RunAsync(Func<CancellationToken, Task> load)
    {
        try
        {
            await load(CancellationToken.None);
        }
        catch (Exception ex)
        {
            App.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(SettingsViewLoad)).LogError(ex, "A settings page could not load");
        }
    }
}
