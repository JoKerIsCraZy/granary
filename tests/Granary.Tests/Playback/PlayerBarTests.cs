using Granary.Core.Playback;

namespace Granary.Tests.Playback;

/// <summary>The right of the player's bar: its buttons in the profile's order, and which it hides.</summary>
public sealed class PlayerBarTests
{
    private static readonly PlayerButton[] Today =
    [
        PlayerButton.Volume, PlayerButton.SleepTimer, PlayerButton.Audio, PlayerButton.Subtitles, PlayerButton.Chapters,
        PlayerButton.Companion, PlayerButton.Settings, PlayerButton.Fill, PlayerButton.PlaybackInfo, PlayerButton.EditMarkers,
        PlayerButton.MiniView, PlayerButton.FullScreen,
    ];

    [Fact]
    public void TheDefault_IsTodaysBar_EveryButtonShown()
    {
        var bar = PlayerBar.Default;

        Assert.Equal(Today, bar.Order);
        Assert.All(Today, button => Assert.True(bar.Shows(button)));
        Assert.True(bar.IsDefault);
        Assert.Equal(Today, PlayerBar.Buttons.Select(info => info.Button));
    }

    [Fact]
    public void EachButton_HasItsOwnId()
    {
        Assert.Equal(PlayerBar.Buttons.Count, PlayerBar.Buttons.Select(info => info.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal("sleep_timer", PlayerBar.Buttons.Single(info => info.Button == PlayerButton.SleepTimer).Id);
    }

    [Fact]
    public void AButtonHidden_IsNoLongerShown_AndShownAgain_TheBarIsTodays()
    {
        var hidden = PlayerBar.Default.WithShown(PlayerButton.PlaybackInfo, false);

        Assert.False(hidden.Shows(PlayerButton.PlaybackInfo));
        Assert.False(hidden.PlaybackInfo);
        Assert.False(hidden.IsDefault);
        Assert.Equal(PlayerBar.Default, hidden.WithShown(PlayerButton.PlaybackInfo, true));
    }

    [Fact]
    public void AButtonMoved_TakesTheNextPlace_AndMovedBack_TheBarIsTodays()
    {
        var moved = PlayerBar.Default.WithMoved(PlayerButton.Audio, -1);

        Assert.Equal([PlayerButton.Volume, PlayerButton.Audio, PlayerButton.SleepTimer], moved.Order.Take(3));
        Assert.False(moved.IsDefault);
        Assert.Equal(PlayerBar.Default, moved.WithMoved(PlayerButton.Audio, 1));
    }

    [Fact]
    public void TheFirstMovedUp_AndTheLastMovedDown_StayWhereTheyAre()
    {
        Assert.Equal(PlayerBar.Default, PlayerBar.Default.WithMoved(PlayerButton.Volume, -1));
        Assert.Equal(PlayerBar.Default, PlayerBar.Default.WithMoved(PlayerButton.FullScreen, 1));
    }

    [Fact]
    public void AWideBar_KeepsTheLessFrequentButtonsInMore_WhichStandsBeforeFullScreen()
    {
        Assert.Equal(
            [PlayerButton.Volume, PlayerButton.SleepTimer, PlayerButton.Audio, PlayerButton.Subtitles, PlayerButton.Chapters,
             PlayerButton.Companion, PlayerButton.Settings, null, PlayerButton.FullScreen],
            PlayerBar.Default.Rail(isCompact: false));
        Assert.Equal([PlayerButton.Fill, PlayerButton.PlaybackInfo, PlayerButton.EditMarkers, PlayerButton.MiniView],
            PlayerBar.Default.More(isCompact: false));
    }

    [Fact]
    public void ACompactBar_LeavesSubtitlesCompanionSettingsAndFullScreen_AndMoreStartsWithTheVolume()
    {
        Assert.Equal([PlayerButton.Subtitles, PlayerButton.Companion, PlayerButton.Settings, null, PlayerButton.FullScreen],
            PlayerBar.Default.Rail(isCompact: true));
        Assert.Equal(
            [PlayerButton.Volume, PlayerButton.SleepTimer, PlayerButton.Audio, PlayerButton.Chapters, PlayerButton.Fill,
             PlayerButton.PlaybackInfo, PlayerButton.EditMarkers, PlayerButton.MiniView],
            PlayerBar.Default.More(isCompact: true));
    }

    [Fact]
    public void More_FollowsTheProfilesOrder_AndStandsAtTheFirstOfItsOwnButtons()
    {
        var bar = PlayerBar.Default.WithMoved(PlayerButton.MiniView, -1);
        for (int i = 0; i < 7; i++)
        {
            bar = bar.WithMoved(PlayerButton.Fill, -1);
        }

        Assert.Equal([null, PlayerButton.Volume, PlayerButton.SleepTimer], bar.Rail(isCompact: false).Take(3));
        Assert.Equal([PlayerButton.Fill, PlayerButton.PlaybackInfo, PlayerButton.MiniView, PlayerButton.EditMarkers], bar.More(isCompact: false));
        Assert.Single(bar.Rail(isCompact: true), button => button is null);
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, true)]
    public void WithItsOwnButtonsHidden_MoreShowsOnlyInACompactBar_ThatHasSomethingForIt(bool isCompact, bool hasChapters, bool shown)
    {
        PlayerButton[] hidden =
        [
            PlayerButton.Fill, PlayerButton.PlaybackInfo, PlayerButton.MiniView, PlayerButton.Volume, PlayerButton.SleepTimer,
            PlayerButton.Audio,
        ];
        var bar = new PlayerBar([], hidden);

        Assert.Equal(shown, bar.HasMore(isCompact, canEditMarkers: false, hasSleepTimer: true, hasAudioTracks: true, hasChapters));
        Assert.True(bar.HasMore(isCompact, canEditMarkers: true, hasSleepTimer: false, hasAudioTracks: false, hasChapters: false));
        Assert.True(PlayerBar.Default.HasMore(isCompact, false, false, false, false));
    }

    [Fact]
    public void AButtonTheProfileHasNotPlaced_TakesItsOwnPlace_AfterTheOneBeforeItByDefault()
    {
        // Saved before Chapters and Fill screen came: they show where they belong, around what the profile moved.
        var bar = new PlayerBar(
            [PlayerButton.FullScreen, PlayerButton.Volume, PlayerButton.SleepTimer, PlayerButton.Audio, PlayerButton.Subtitles,
             PlayerButton.Settings, PlayerButton.PlaybackInfo, PlayerButton.EditMarkers, PlayerButton.MiniView],
            []);

        Assert.Equal(
            [PlayerButton.FullScreen, PlayerButton.Volume, PlayerButton.SleepTimer, PlayerButton.Audio, PlayerButton.Subtitles,
             PlayerButton.Chapters, PlayerButton.Companion, PlayerButton.Settings, PlayerButton.Fill, PlayerButton.PlaybackInfo,
             PlayerButton.EditMarkers, PlayerButton.MiniView],
            bar.Order);
        Assert.True(bar.Shows(PlayerButton.Chapters));
    }

    [Fact]
    public void ANewFirstButton_ComesFirst()
    {
        var bar = new PlayerBar([PlayerButton.Audio, PlayerButton.SleepTimer], []);

        Assert.Equal([PlayerButton.Volume, PlayerButton.Audio, PlayerButton.Subtitles], bar.Order.Take(3));
        Assert.Equal(Today.Length, bar.Order.Count);
    }

    [Fact]
    public void AButtonNamedTwice_ShowsOnce()
    {
        var bar = new PlayerBar([PlayerButton.Audio, PlayerButton.Audio, PlayerButton.Volume], []);

        Assert.Equal(Today.Length, bar.Order.Count);
        Assert.Equal(PlayerButton.Audio, bar.Order[0]);
    }

    [Fact]
    public void ABarOfTheSameButtons_InTheSameOrder_IsTheSameBar()
    {
        var one = new PlayerBar(Today.Reverse(), [PlayerButton.Fill, PlayerButton.Volume]);
        var other = new PlayerBar(Today.Reverse(), [PlayerButton.Volume, PlayerButton.Fill]);

        Assert.Equal(one, other);
        Assert.Equal(one.GetHashCode(), other.GetHashCode());
        Assert.NotEqual(one, other.WithShown(PlayerButton.Fill, true));
    }

    [Theory]
    [InlineData(PlayerKey.Mute, PlayerButton.Volume)]
    [InlineData(PlayerKey.Volume, PlayerButton.Volume)]
    [InlineData(PlayerKey.Subtitles, PlayerButton.Subtitles)]
    [InlineData(PlayerKey.Chapters, PlayerButton.Chapters)]
    [InlineData(PlayerKey.MiniView, PlayerButton.MiniView)]
    [InlineData(PlayerKey.FullScreen, PlayerButton.FullScreen)]
    public void AKey_WorksWhileItsButtonShows_AndDoesNothingOnceItIsHidden(PlayerKey key, PlayerButton button)
    {
        Assert.Equal(button, PlayerBar.ButtonOf(key));
        Assert.True(PlayerBar.Default.AllowsKey(key, isMinimized: false));
        Assert.False(PlayerBar.Default.WithShown(button, false).AllowsKey(key, isMinimized: false));
        Assert.True(PlayerBar.Default.WithShown(PlayerButton.Fill, false).AllowsKey(key, isMinimized: false));
    }

    [Theory]
    [InlineData(PlayerKey.Mute, true)]
    [InlineData(PlayerKey.Volume, true)]
    [InlineData(PlayerKey.Subtitles, false)]
    [InlineData(PlayerKey.Chapters, false)]
    public void TheMinimizedBar_KeepsItsOwnMute_AndTheVolumeKeys(PlayerKey key, bool allowed)
    {
        var bar = PlayerBar.Default.WithShown(PlayerBar.ButtonOf(key), false);

        Assert.Equal(allowed, bar.AllowsKey(key, isMinimized: true));
    }

    [Theory]
    [InlineData(true, true, "", PlayerButton.Audio)]
    [InlineData(false, true, "", PlayerButton.Subtitles)]
    [InlineData(false, false, "", PlayerButton.Settings)]
    [InlineData(true, true, "Audio", PlayerButton.Subtitles)]
    [InlineData(true, false, "Audio", PlayerButton.Settings)]
    [InlineData(true, true, "Audio,Subtitles", PlayerButton.Settings)]
    [InlineData(true, true, "Audio,Subtitles,Settings", null)]
    [InlineData(false, false, "Settings", null)]
    public void Down_OpensTheFirstMenuThatShows_AudioSubtitlesOrSettings_AndNoneThatIsHidden(
        bool canChooseAudio, bool hasSubtitleMenu, string hidden, PlayerButton? expected)
    {
        var bar = hidden.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Aggregate(PlayerBar.Default, (current, name) => current.WithShown(Enum.Parse<PlayerButton>(name), false));

        Assert.Equal(expected, bar.MenuOnDown(canChooseAudio, hasSubtitleMenu));
    }

    [Fact]
    public void ALiveChannel_LeavesOutWhatOnlyAFileHas()
    {
        var bar = PlayerBar.Default.ForChannel(isLive: true, hasSettings: true);

        Assert.Equal([PlayerButton.Volume, PlayerButton.SleepTimer, PlayerButton.Subtitles, PlayerButton.FullScreen], bar.Order.Where(bar.Shows));
        Assert.False(bar.AllowsKey(PlayerKey.MiniView, isMinimized: false));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AScheduledChannel_KeepsTheTracks_AndSettingsWhileThereAreAny(bool hasSettings)
    {
        var bar = PlayerBar.Default.WithShown(PlayerButton.Fill, false).ForChannel(isLive: false, hasSettings);

        Assert.Equal((hasSettings, true, true, true), (bar.Settings, bar.Audio, bar.Chapters, bar.PlaybackInfo));
        Assert.Equal((false, false, false), (bar.Fill, bar.MiniView, bar.EditMarkers));
    }

    [Fact]
    public void EverythingHidden_IsAllowed()
    {
        var bar = Today.Aggregate(PlayerBar.Default, (current, button) => current.WithShown(button, false));

        Assert.All(Today, button => Assert.False(bar.Shows(button)));
        Assert.Equal(Today, bar.Order);
    }
}
