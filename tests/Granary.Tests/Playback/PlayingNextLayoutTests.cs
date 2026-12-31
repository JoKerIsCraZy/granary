using Granary.Core.Playback;

namespace Granary.Tests.Playback;

/// <summary>The Playing Next screen's measures, as the web's PlayingNextScreen.tsx has them.</summary>
public sealed class PlayingNextLayoutTests
{
    [Fact]
    public void AWidePlayer_HasTheEpisodeLargeBesideTheColumn()
    {
        var layout = PlayingNextLayout.For(1920, 1080);

        Assert.True(layout.IsBeside);
        // 44 % of the width would be 845.
        Assert.Equal(832, layout.VideoWidth);
        Assert.Equal(928, layout.ColumnStart);
        Assert.Equal(544, layout.ColumnWidth);
        // 16:9 would be 306 high.
        Assert.Equal(300, layout.StillHeight);
        Assert.Equal(173, layout.DeckCardWidth);
    }

    [Fact]
    public void TheNarrowestWithTheEpisodeBeside_GivesTheColumnWhatIsLeft()
    {
        var layout = PlayingNextLayout.For(1024, 768);

        Assert.True(layout.IsBeside);
        Assert.Equal(450.56, layout.VideoWidth, 2);
        Assert.Equal(1024, layout.ColumnStart + layout.ColumnWidth + layout.ColumnEnd, 2);
        Assert.Equal(230.4, layout.StillHeight, 2);
    }

    [Fact]
    public void ANarrowerPlayer_KeepsTheEpisodeInTheCorner_AndTheColumnInTheMiddle()
    {
        var layout = PlayingNextLayout.For(1023, 700);

        Assert.False(layout.IsBeside);
        Assert.Equal(320, layout.VideoWidth);
        Assert.Equal(PlayingNextLayout.WidestColumn, layout.ColumnWidth);
        Assert.Equal(210, layout.StillHeight);
    }

    [Theory]
    [InlineData(800, 3)]
    [InlineData(700, 2)]
    public void OnDeck_ShowsWholeCards(double width, int cards)
    {
        var layout = PlayingNextLayout.For(width, 700);

        double shown = (layout.DeckCardWidth + layout.DeckSpacing) * cards - layout.DeckSpacing;
        Assert.InRange(shown, layout.ColumnWidth - cards, layout.ColumnWidth);
    }

    [Fact]
    public void ThePlayerWithoutASizeYet_HasNoNegativeMeasures()
    {
        var layout = PlayingNextLayout.For(0, 0);

        Assert.Equal(0, layout.ColumnWidth);
        Assert.Equal(0, layout.StillHeight);
        Assert.Equal(0, layout.DeckCardWidth);
    }
}
