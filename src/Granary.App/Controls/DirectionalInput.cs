namespace Granary.App.Controls;

/// <summary>WinUI counts horizontal offsets from the start of the row. A stick and a wheel tilt point at a side of the screen.</summary>
internal static class DirectionalInput
{
    public static double ScrollDelta(double right, bool rightToLeft) => rightToLeft ? -right : right;

    // With Shift, a turn towards the viewer advances through the row in either language.
    public static double WheelDelta(double delta, bool tilted, bool rightToLeft) =>
        tilted ? ScrollDelta(delta, rightToLeft) : -delta;

    // As WinUI's SliderKeyProcess does for arrow keys. A vertical slider only follows IsDirectionReversed.
    public static int SliderStep(int step, bool vertical, bool rightToLeft, bool reversed) =>
        reversed ^ (!vertical && rightToLeft) ? -step : step;
}
