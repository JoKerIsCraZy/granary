using Granary.Core.Playback;

namespace Granary.Tests.Playback;

/// <summary>Where the player's controls change shape, in the steps of the web's player-hud.css.</summary>
public sealed class PlayerHudLayoutTests
{
    [Theory]
    [InlineData(1600, true, true, 96)]
    [InlineData(1599, true, true, 72)]
    [InlineData(1536, true, true, 72)]
    [InlineData(1535, false, true, 72)]
    [InlineData(1280, false, true, 72)]
    [InlineData(1279, false, false, 96)]
    [InlineData(1024, false, false, 96)]
    public void AWidePlayer_DropsTheLabels_ThenTheVolumeSlider(double width, bool labels, bool slider, double sliderWidth)
    {
        var hud = PlayerHudLayout.For(width);

        Assert.False(hud.IsCompact);
        Assert.False(hud.IsTransportOverPicture);
        Assert.Equal((labels, slider, sliderWidth), (hud.ShowsRailLabels, hud.ShowsVolumeSlider, hud.VolumeSliderWidth));
        Assert.Equal(slider, hud.ShowsSettingsLabel);
        Assert.True(hud.CutsAtChapters);
    }

    [Theory]
    [InlineData(1023, true, false, true)]
    [InlineData(960, true, false, true)]
    [InlineData(959, false, false, true)]
    [InlineData(768, false, false, true)]
    [InlineData(767, false, true, true)]
    [InlineData(640, false, true, true)]
    [InlineData(639, false, true, false)]
    [InlineData(0, false, true, false)]
    public void ANarrowPlayer_IsCompact_AndLiftsTheTransportOverThePicture(double width, bool settingsLabel, bool lifted, bool cuts)
    {
        var hud = PlayerHudLayout.For(width);

        Assert.True(hud.IsCompact);
        Assert.False(hud.ShowsRailLabels);
        Assert.False(hud.ShowsVolumeSlider);
        Assert.Equal((settingsLabel, lifted, cuts), (hud.ShowsSettingsLabel, hud.IsTransportOverPicture, hud.CutsAtChapters));
        Assert.Equal(!cuts, hud.IsTight);
    }

    [Theory]
    [InlineData(1600, true, false, false, false)]
    [InlineData(1023, false, false, false, false)]
    [InlineData(700, false, true, false, false)]
    [InlineData(560, false, true, true, false)]
    [InlineData(559, false, true, true, true)]
    public void ALiveChannel_KeepsItsFewButtonsInOneRow_AtEveryWidth(double width, bool slider, bool narrow, bool tight, bool compact)
    {
        var hud = PlayerHudLayout.For(width, isLive: true);

        Assert.Equal((true, compact, false, false), (hud.IsLive, hud.IsCompact, hud.IsTransportOverPicture, hud.ShowsRailLabels));
        Assert.Equal((slider, narrow, tight), (hud.ShowsVolumeSlider, hud.IsNarrow, hud.IsTight));
        Assert.NotEqual(PlayerHudLayout.For(width), hud);
    }

    // At 768 pixels with both episode buttons and the remote's icon, the middle would put Next episode under the buttons.
    [Theory]
    [InlineData(900, 300, 200, 300)]
    [InlineData(768, 360, 240, 164)]
    [InlineData(500, 360, 240, 0)]
    public void TheCompactTransport_KeepsTheMiddle_UntilTheButtonsNeedTheRoom(double width, double transport, double buttons, double left) =>
        Assert.Equal(left, PlayerHudLayout.CompactTransportLeft(width, transport, buttons, 4));

    [Fact]
    public void TwoWidthsOfTheSameStep_AreTheSameLayout()
    {
        Assert.Equal(PlayerHudLayout.For(1300), PlayerHudLayout.For(1500));
        Assert.NotEqual(PlayerHudLayout.For(1023), PlayerHudLayout.For(1024));
    }
}
