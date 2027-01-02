using Granary.Core.ViewModels.Player.Companion;

namespace Granary.Tests.ViewModels.Companion;

/// <summary>When the playhead is back before the place a text was made for.</summary>
public sealed class CompanionPlayheadTests
{
    private const double Place = 600;
    private readonly CompanionPlayhead _at = new(Place);

    [Theory]
    [InlineData(599, false, true)]
    [InlineData(600, false, false)]
    [InlineData(900, false, false)]
    [InlineData(300, true, false)]
    public void ASeek_IsBehindOnlyAsTheViewersOwn(double to, bool isReplay, bool expected)
    {
        _at.Sought(to, isReplay, Place, out bool isBehind);

        Assert.Equal(expected, isBehind);
    }

    [Fact]
    public void InARoom_AMoveBackOfSomeoneElse_IsBehind_ASettlingStreamIsNot()
    {
        var settled = _at.Moved(598.5, Place, out bool isSettlingBehind);
        settled.Moved(400, Place, out bool isBehind);

        Assert.False(isSettlingBehind);
        Assert.True(isBehind);
    }

    [Fact]
    public void AReplay_StartsTheCountAgainWhereItLands()
    {
        var replaying = _at.Sought(300, isReplay: true, Place, out _).Moved(300.5, Place, out bool isLandingBehind);
        var on = replaying.Moved(320, Place, out _);
        on.Moved(310, Place, out bool isBehind);

        Assert.False(isLandingBehind);
        Assert.Equal(new CompanionPlayhead(320), on);
        Assert.True(isBehind);
    }
}
