using Granary.App.Services;
using Granary.Core.Texts;
using Microsoft.UI.Xaml;

namespace Granary.App.Views;

public sealed partial class PlayerPage
{
    public string PlaybackInfoHeading(bool preview) =>
        preview ? AppText.Get("web.settings.subtitleAppearance.preview.title") : AppText.Get("web.player.info.title");

    public string PlaybackPreviewAction(bool preview) =>
        preview ? AppText.Get("common.back") : AppText.Get("web.settings.webhooks.detail.copy");

    public string PlaybackPreviewName(bool preview) =>
        preview ? AppText.Get("common.back") : AppText.Get("granary.player.info.preview");

    private void OnCopyPlaybackInfoClick(object sender, RoutedEventArgs e) => ViewModel.CopyPlaybackInfo(SecretClipboard.Copy);
}
