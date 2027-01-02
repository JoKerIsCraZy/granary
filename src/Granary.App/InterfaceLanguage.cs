using Granary.Core.Texts;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace Granary.App;

/// <summary>The selected language and reading direction at the root of each visual tree.</summary>
internal static class InterfaceLanguage
{
    public static void ApplyTo(FrameworkElement root)
    {
        var language = AppText.Language;
        root.Language = language.Tag;
        root.FlowDirection = language.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    }

    // WinUI puts a dialog created outside the page in its own popup (ContentDialog_Partial.cpp,
    // EntireControlInPopup). Its XamlRoot identifies the window but does not make it a child of the page.
    public static IAsyncOperation<ContentDialogResult> ShowLocalizedAsync(this ContentDialog dialog)
    {
        ApplyTo(dialog);
        return dialog.ShowAsync();
    }
}
