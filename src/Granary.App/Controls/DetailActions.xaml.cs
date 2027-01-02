using System.ComponentModel;
using Granary.App.Services;
using Granary.Core.Texts;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Collections;
using Granary.Core.ViewModels.Detail;
using Granary.Core.ViewModels.Issues;
using Granary.Core.ViewModels.WatchParty;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls;

/// <summary>A title's buttons and their dialogs, for <see cref="DetailHero"/> and <see cref="SeasonDetailsPanel"/>.</summary>
public sealed partial class DetailActions : UserControl
{
    public static readonly DependencyProperty ViewModelProperty =
        DependencyProperty.Register(nameof(ViewModel), typeof(ItemDetailViewModel), typeof(DetailActions), new PropertyMetadata(null, OnViewModelChanged));

    // The Info dialog: wide, most of the window's height.
    private const double InfoWidth = 980;
    private const double InfoHeightShare = 0.86;
    private const double InfoChrome = 170;

    public DetailActions()
    {
        Party = App.Services.GetRequiredService<StartPartyViewModel>();
        Party.CopyText = SecretClipboard.Copy;
        Report = App.Services.GetRequiredService<ReportProblemViewModel>();
        Seasons = App.Services.GetRequiredService<RequestMissingSeasonsViewModel>();
        InitializeComponent();
        // The menu's Watch Party entry follows the page, the server's rooms and this profile's room while the buttons show.
        // Loaded and Unloaded can come out of order (an Unloaded after the next Loaded), so they are counted: only the
        // last Unloaded lets go, and the session and the server's rooms, which live for the whole app, no longer hold the
        // page.
        Loaded += (_, _) =>
        {
            _loads++;
            if (ViewModel is { } page)
            {
                Party.Attach(page);
                Report.Attach(page);
                Seasons.Attach(page);
            }
        };
        Unloaded += (_, _) =>
        {
            _loads = Math.Max(0, _loads - 1);
            if (_loads == 0)
            {
                Party.Detach();
                Report.Detach();
                Seasons.Detach();
            }
        };
    }

    private int _loads;

    // A view model set or swapped while the buttons show: the Watch Party entry follows the new one, and none without one.
    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not DetailActions { _loads: > 0 } actions)
        {
            return;
        }
        if (e.NewValue is ItemDetailViewModel page)
        {
            actions.Party.Attach(page);
            actions.Report.Attach(page);
            actions.Seasons.Attach(page);
        }
        else
        {
            actions.Party.Detach();
            actions.Report.Detach();
            actions.Seasons.Detach();
        }
    }

    /// <summary>"Start a Watch Party" in the More menu, and the sheet it opens.</summary>
    public StartPartyViewModel Party { get; }

    /// <summary>"Report an issue" in the More menu, and the dialog it opens.</summary>
    public ReportProblemViewModel Report { get; }

    /// <summary>"Request Seasons" in the More menu of a series, and the dialog it opens.</summary>
    public RequestMissingSeasonsViewModel Seasons { get; }

    /// <summary>Play, where keyboard focus starts.</summary>
    public Control Play => PlayButton;

    /// <summary>Always the size of a narrow window's; set in markup.</summary>
    public bool IsSmall { get; set; }

    public ItemDetailViewModel? ViewModel
    {
        get => (ItemDetailViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    // Static helpers because x:Bind function bindings call them. ⋯ shows for any of its groups: the page's own entries, the
    // Watch Party's, and the info group of Media Info and Report an issue, which has a line before it after another group.
    public static Visibility ShowsMore(bool page, bool party, bool mediaInfo, bool report) =>
        page || party || mediaInfo || report ? Visibility.Visible : Visibility.Collapsed;

    // The line between the playback group and the library's, when both have an entry.
    public static Visibility LineAfterPlayback(bool shuffle, bool markUnwatched, bool library, bool download) =>
        (shuffle || markUnwatched) && (library || download) ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility LineBeforeInfo(bool page, bool party, bool mediaInfo, bool report) =>
        (page || party) && (mediaInfo || report) ? Visibility.Visible : Visibility.Collapsed;

    // The thumbs-down, filled once the title is marked; the icon font of Windows 10 has only its outline.
    public static string InterestGlyph(bool isNotInterested) =>
        isNotInterested && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) ? "\uF3C0" : "\uE8E0";

    // Everything the hero leaves out: the full overview, ratings, cast and crew by job, and each file's facts.
    private async void OnInfoClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { } item || XamlRoot is not { } root)
        {
            return;
        }
        var panel = new DetailInfoPanel(item.InfoSections);
        // A resized window resizes the open dialog's list.
        void Fit(XamlRoot sender, XamlRootChangedEventArgs args) => panel.MaxHeight = PanelHeight(sender);
        try
        {
            panel.MaxHeight = PanelHeight(root);
            var dialog = new ContentDialog
            {
                XamlRoot = root,
                Title = item.DisplayTitle,
                Content = panel,
                CloseButtonText = AppText.Get("web.ui.close"),
                DefaultButton = ContentDialogButton.Close,
            };
            dialog.Resources["ContentDialogMaxWidth"] = InfoWidth;
            dialog.Resources["ContentDialogMaxHeight"] = root.Size.Height * InfoHeightShare;
            root.Changed += Fit;
            await dialog.ShowAsync();
        }
        catch (Exception ex)
        {
            // async void: nothing may escape (another dialog may already be open).
            App.Services.GetRequiredService<ILogger<DetailActions>>().LogWarning("The Info dialog could not be shown: {Error}", ex.GetType().Name);
        }
        finally
        {
            root.Changed -= Fit;
        }
    }

    private static double PanelHeight(XamlRoot root) => Math.Max(240, root.Size.Height * InfoHeightShare - InfoChrome);

    private string ActionGlyph(bool isBook) => isBook ? "\uE8F1" : "\uF5B0";

    // The web's StartPartySheet, in a dialog: it closes once the room opened (or the profile it was for is gone), or with
    // Cancel, which leaves focus where the menu was.
    private async void OnStartWatchPartyClick(object sender, RoutedEventArgs e)
    {
        if (XamlRoot is not { } root || !Party.Open())
        {
            return;
        }
        var focus = (sender as Control)?.FocusState is FocusState.Keyboard ? FocusState.Keyboard : FocusState.Programmatic;
        StartPartyPanel? panel = null;
        ContentDialog? dialog = null;
        void CloseWhenDone(object? s, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(StartPartyViewModel.IsDone) && Party.IsDone)
            {
                dialog?.Hide();
            }
        }
        Party.PropertyChanged += CloseWhenDone;
        try
        {
            panel = new StartPartyPanel(Party);
            dialog = new ContentDialog
            {
                XamlRoot = root,
                Content = panel,
                CloseButtonText = AppText.Get("common.cancel"),
                DefaultButton = ContentDialogButton.None,
            };
            AutomationProperties.SetName(dialog, AppText.Get("web.watchTogether.startSheet.title"));
            await dialog.ShowAsync();
            if (!Party.IsDone && IsLoaded)
            {
                MoreButton.Focus(focus);
            }
        }
        catch (Exception ex)
        {
            // async void: nothing may escape (another dialog may already be open).
            App.Services.GetRequiredService<ILogger<DetailActions>>().LogWarning("The Watch Party sheet could not be shown: {Error}", ex.GetType().Name);
        }
        finally
        {
            Party.PropertyChanged -= CloseWhenDone;
            panel?.Detach();
            Party.Close();
        }
    }

    // The files as they are now, read before the dialog opens. Focus goes back to the More button, where the menu was.
    private async void OnMediaInfoClick(object sender, RoutedEventArgs e)
    {
        if (XamlRoot is { } root && ViewModel?.MediaInfo() is { } sheet)
        {
            await MediaInfoPanel.ShowAsync(root, sheet);
            if (IsLoaded)
            {
                MoreButton.Focus(FocusState.Programmatic);
            }
        }
    }

    // Focus goes back to the More button, where the menu was.
    private async void OnRequestSeasonsClick(object sender, RoutedEventArgs e)
    {
        if (XamlRoot is { } root)
        {
            await RequestMissingSeasonsPanel.ShowAsync(root, Seasons);
            if (IsLoaded)
            {
                MoreButton.Focus(FocusState.Programmatic);
            }
        }
    }

    // Focus goes back to the More button, where the menu was.
    private async void OnReportClick(object sender, RoutedEventArgs e)
    {
        if (XamlRoot is { } root)
        {
            await ReportProblemPanel.ShowAsync(root, Report);
            if (IsLoaded)
            {
                MoreButton.Focus(FocusState.Programmatic);
            }
        }
    }

    // The web's "Add to a collection": the profile's own manual collections, ticked where the title is in them.
    private async void OnAddToCollectionClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not { ContentId.Length: > 0 } item)
        {
            return;
        }
        try
        {
            var collections = App.Services.GetRequiredService<AddToCollectionViewModel>();
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = AppText.Get("web.collections.addToCollection.title"),
                Content = new AddToCollectionPanel(collections),
                CloseButtonText = AppText.Get("common.done"),
                DefaultButton = ContentDialogButton.Close,
            };
            var shown = dialog.ShowAsync();
            try
            {
                await collections.LoadAsync(item.ContentId, item.DisplayTitle);
            }
            catch
            {
                // Not left open, empty and loading.
                dialog.Hide();
                throw;
            }
            await shown;
            // The title may be in other collections now: once the ticks still on their way are answered, the page's collections
            // row reads them again, as the web's and the apps' rows follow a change of the title's collections.
            await collections.WritesSettled;
            await item.RefreshCollectionsAsync();
        }
        catch (Exception ex)
        {
            // async void: nothing may escape. A failed read or tick is the dialog's to say; this is anything else.
            App.Services.GetRequiredService<ILogger<DetailActions>>().LogError(ex, "Add to collection could not be shown");
        }
    }
}
