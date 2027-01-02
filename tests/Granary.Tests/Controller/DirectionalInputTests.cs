using Granary.App.Controls;

namespace Granary.Tests.Controller;

public sealed class DirectionalInputTests
{
    [Theory]
    [InlineData(false, 120)]
    [InlineData(true, -120)]
    public void ATiltAndTheStick_MoveInTheSamePhysicalDirection(bool rightToLeft, double expected)
    {
        Assert.Equal(expected, DirectionalInput.ScrollDelta(120, rightToLeft));
        Assert.Equal(-expected, DirectionalInput.ScrollDelta(-120, rightToLeft));
        Assert.Equal(expected, DirectionalInput.WheelDelta(120, tilted: true, rightToLeft));
        Assert.Equal(-expected, DirectionalInput.WheelDelta(-120, tilted: true, rightToLeft));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ShiftAndTheWheel_PageThroughTheRowInReadingOrder(bool rightToLeft)
    {
        Assert.Equal(120, DirectionalInput.WheelDelta(-120, tilted: false, rightToLeft));
        Assert.Equal(-120, DirectionalInput.WheelDelta(120, tilted: false, rightToLeft));
    }

    [Theory]
    [InlineData(false, false, 1)]
    [InlineData(false, true, -1)]
    [InlineData(true, false, 1)]
    [InlineData(true, true, 1)]
    public void ThePad_FollowsTheDirectionOfTheFocusedSlider(bool vertical, bool rightToLeft, int step)
    {
        Assert.Equal(step, DirectionalInput.SliderStep(1, vertical, rightToLeft, reversed: false));
        Assert.Equal(-step, DirectionalInput.SliderStep(-1, vertical, rightToLeft, reversed: false));
        Assert.Equal(-step, DirectionalInput.SliderStep(1, vertical, rightToLeft, reversed: true));
    }
}
