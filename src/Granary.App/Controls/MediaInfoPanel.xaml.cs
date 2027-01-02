using Granary.Core.Texts;
using Granary.Core.ViewModels.Detail;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls;

/// <summary>The content of "Media Info": what the server found in each of a title's files.</summary>
public sealed partial class MediaInfoPanel : UserControl
{
    // The web's max-w-2xl, and the share of the window's height its dialog may take.
    private const double DialogWidth = 672;
    private const double DialogHeightShare = 0.86;
    private const double DialogChrome = 190;
    private const double LeastHeight = 200;

    public MediaInfoPanel(MediaInfoSheet sheet)
    {
        InitializeComponent();
        // One file needs no heading to fold its facts under.
        Files.ItemTemplate = (DataTemplate)Resources[sheet.IsSingle ? "SectionTemplate" : "VersionTemplate"];
        Files.ItemsSource = sheet.IsSingle ? sheet.Versions[0].Sections : sheet.Versions;
    }

    // Static because x:Bind function bindings in the template call it on the type.
    public static string Heading(string title) => AppText.Upper(title);

    /// <summary>Shows <paramref name="sheet"/> until the viewer closes it.</summary>
    internal static async Task ShowAsync(XamlRoot root, MediaInfoSheet sheet)
    {
        MediaInfoPanel? panel = null;
        // A resized window resizes the open dialog's list.
        void Fit(XamlRoot sender, XamlRootChangedEventArgs args) => panel?.MaxHeight = PanelHeight(sender);
        try
        {
            panel = new MediaInfoPanel(sheet) { MaxHeight = PanelHeight(root) };
            var dialog = new ContentDialog
            {
                XamlRoot = root,
                Title = Title(sheet),
                Content = panel,
                CloseButtonText = AppText.Get("web.ui.close"),
                DefaultButton = ContentDialogButton.Close,
            };
            dialog.Resources["ContentDialogMinWidth"] = Math.Min(DialogWidth, root.Size.Width);
            dialog.Resources["ContentDialogMaxWidth"] = DialogWidth;
            dialog.Resources["ContentDialogMaxHeight"] = root.Size.Height * DialogHeightShare;
            root.Changed += Fit;
            await dialog.ShowAsync();
        }
        catch (Exception ex)
        {
            // Another dialog may already be open.
            App.Services.GetRequiredService<ILogger<MediaInfoPanel>>().LogWarning("Media Info could not be shown: {Error}", ex.GetType().Name);
        }
        finally
        {
            root.Changed -= Fit;
        }
    }

    // A hairline between two rows, none over the first.
    private void OnRowPrepared(ItemsRepeater sender, ItemsRepeaterElementPreparedEventArgs args) =>
        ((Grid)args.Element).BorderThickness = new Thickness(0, args.Index == 0 ? 0 : 1, 0, 0);

    private static double PanelHeight(XamlRoot root) => Math.Max(LeastHeight, (root.Size.Height * DialogHeightShare) - DialogChrome);

    // "Media Info" over the title it is about.
    private static StackPanel Title(MediaInfoSheet sheet) => new()
    {
        Spacing = 4,
        Margin = new Thickness(0, 0, 0, 8),
        Children =
        {
            new TextBlock { Text = AppText.Get("web.detail.mediaInfo.title"), FontSize = 18, FontFamily = Font("SiloFontSemiBold") },
            new TextBlock
            {
                Text = sheet.Title,
                FontSize = 14,
                FontFamily = Font("SiloFontRegular"),
                // Not the weight of the dialog's title, which it stands in.
                FontWeight = FontWeights.Normal,
                Foreground = (Brush)Application.Current.Resources["SiloMutedBrush"],
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextWrapping = TextWrapping.NoWrap,
            },
        },
    };

    private static FontFamily Font(string key) => (FontFamily)Application.Current.Resources[key];
}
