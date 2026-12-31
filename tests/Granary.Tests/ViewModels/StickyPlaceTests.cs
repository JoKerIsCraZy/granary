using Granary.Core.ViewModels;

namespace Granary.Tests.ViewModels;

/// <summary>How far a panel follows the scroll in its column.</summary>
public sealed class StickyPlaceTests
{
    [Fact]
    public void APanel_GoesDownToTheEndOfItsColumn() =>
        Assert.Equal(new StickyPlace(500, 900), StickyPlace.Of(top: 500, height: 400, columnEnd: 1800, view: 1000));

    [Fact]
    public void AColumnAsShortAsItsPanel_LeavesNoWay() =>
        Assert.Equal(0, StickyPlace.Of(top: 500, height: 400, columnEnd: 880, view: 1000).Room);

    [Fact]
    public void APanelTallerThanTheView_StaysPut() =>
        Assert.Equal(0, StickyPlace.Of(top: 500, height: 400, columnEnd: 1800, view: 440).Room);
}
