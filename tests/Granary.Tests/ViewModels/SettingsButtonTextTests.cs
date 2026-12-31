using Granary.Core.ViewModels.Player;

namespace Granary.Tests.ViewModels;

/// <summary>What screen readers and the tooltip say of the player's settings button: the method, then the speed.</summary>
public sealed class SettingsButtonTextTests
{
    [Theory]
    [InlineData("", "", StreamMethod.None, "Playback settings")]
    [InlineData("", "1.5×", StreamMethod.None, "Playback settings, 1.5×")]
    [InlineData("", "", StreamMethod.DirectPlay, "Playback settings, Direct Play")]
    [InlineData("Auto", "", StreamMethod.DirectStream, "Playback settings, Auto, Direct Streaming")]
    [InlineData("1080p", "1.5×", StreamMethod.Transcode, "Playback settings, 1080p, Transcode, 1.5×")]
    public void TheName_SaysTheQualityTheButtonShows_ThenTheMethod_ThenTheSpeed(string quality, string speedBadge, StreamMethod method, string name) =>
        Assert.Equal(name, SettingsButtonText.Name(quality, speedBadge, method));

    [Theory]
    [InlineData(StreamMethod.None, "Playback settings")]
    [InlineData(StreamMethod.DirectPlay, "Playback settings, Direct Play")]
    [InlineData(StreamMethod.Transcode, "Playback settings, Transcode")]
    public void TheTooltip_SaysTheMethod_WithoutTheSpeedThatShowsBeside(StreamMethod method, string tip) =>
        Assert.Equal(tip, SettingsButtonText.Tip(method));
}
