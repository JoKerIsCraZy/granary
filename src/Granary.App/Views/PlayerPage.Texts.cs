using Granary.Core.Texts;
using Granary.Core.ViewModels;

namespace Granary.App.Views;

// The player's words that x:Bind cannot take from a key alone: headings that the web writes in mixed case and shows in
// capitals, and the names of the delay buttons, which hold their step.
public sealed partial class PlayerPage
{
    public string SourceFileHeading => AppText.Upper(AppText.Get("web.player.quality.sourceFile"));

    public string StreamingQualityHeading => AppText.Upper(AppText.Get("web.player.quality.streamingQuality"));

    public string PartyHeading => AppText.Upper(AppText.Get("web.player.watchTogether.title"));

    public string OnDeckHeading => AppText.Upper(AppText.Get("upNext.onDeck"));

    /// <summary>"Subtitle delay 100ms earlier", as the web's SubtitleMenu names its step buttons.</summary>
    public string SubtitleEarlierName => AppText.Get("web.subtitles.menu.delayEarlier", ("step", SubtitleDelayStepMs));

    public string SubtitleLaterName => AppText.Get("web.subtitles.menu.delayLater", ("step", SubtitleDelayStepMs));

    public string AudioEarlierName => AppText.Get("granary.player.audioDelayEarlier", ("step", PlayerViewModel.AudioDelayStepMs));

    public string AudioLaterName => AppText.Get("granary.player.audioDelayLater", ("step", PlayerViewModel.AudioDelayStepMs));

    /// <summary>Play or Pause on the minimized player's bar, in the words of the web's player bar.</summary>
    public string DockPlayPauseName(bool isPaused) => isPaused ? AppText.Get("web.player.bar.play") : AppText.Get("web.player.bar.pause");
}
