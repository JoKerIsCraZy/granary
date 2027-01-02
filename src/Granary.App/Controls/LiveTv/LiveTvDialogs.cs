using System.Runtime.InteropServices;
using Granary.Core.Texts;
using Granary.Core.ViewModels.LiveTv;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls.LiveTv;

/// <summary>Live TV's three dialogs: the collections and groups to pick from, the collections to hide, and the time zone.</summary>
internal static class LiveTvDialogs
{
    // The web's sm:max-w-md.
    private const double Width = 448;

    public static async Task PickAsync(XamlRoot root, LiveTvPickerViewModel picker)
    {
        var dialog = Create(root, picker.Title);
        dialog.Content = new LiveTvPickerPanel(picker, dialog.Hide) { Width = ContentWidth };
        await ShowAsync(dialog);
    }

    public static async Task ManageCollectionsAsync(XamlRoot root, LiveTvCollectionsViewModel collections)
    {
        var dialog = Create(root, AppText.Get("web.tv.collections.title"));
        dialog.Content = new LiveTvCollectionsPanel(collections) { Width = ContentWidth };
        // A read still under way ends with the dialog.
        dialog.Opened += (_, _) => collections.LoadCommand.Execute(null);
        dialog.Closed += (_, _) => collections.LoadCommand.Cancel();
        await ShowAsync(dialog);
    }

    public static async Task ChooseTimeZoneAsync(XamlRoot root, LiveTvTimeZoneViewModel timeZone)
    {
        var dialog = Create(root, AppText.Get("web.tv.timeZone.title"));
        dialog.Content = new LiveTvTimeZonePanel(timeZone) { Width = ContentWidth };
        dialog.PrimaryButtonText = AppText.Get("common.save");
        dialog.CloseButtonText = AppText.Get("common.cancel");
        dialog.PrimaryButtonClick += async (sender, args) =>
        {
            // Refused or unreachable, the dialog stays and says so.
            var deferral = args.GetDeferral();
            try
            {
                sender.IsPrimaryButtonEnabled = false;
                args.Cancel = !await timeZone.SaveAsync();
            }
            catch (Exception ex)
            {
                // async void: nothing may escape.
                Logger.LogError(ex, "The time zone of Live TV could not be saved");
                args.Cancel = true;
            }
            finally
            {
                sender.IsPrimaryButtonEnabled = true;
                deferral.Complete();
            }
        };
        await ShowAsync(dialog);
    }

    // The dialog's own padding is 24 px on each side.
    private static double ContentWidth => Width - 48;

    private static ILogger Logger => field ??= App.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(LiveTvDialogs));

    private static ContentDialog Create(XamlRoot root, string title)
    {
        var dialog = new ContentDialog { XamlRoot = root, Title = title, CloseButtonText = AppText.Get("web.ui.close") };
        dialog.Resources["ContentDialogMaxWidth"] = Width;
        return dialog;
    }

    private static async Task ShowAsync(ContentDialog dialog)
    {
        try
        {
            await dialog.ShowLocalizedAsync();
        }
        catch (Exception ex) when (ex is InvalidOperationException or COMException)
        {
            // Another dialog is open, or the window is closing: this one does not show.
            Logger.LogWarning("A dialog of Live TV could not be shown ({Failure})", ex.GetType().Name);
        }
    }
}
