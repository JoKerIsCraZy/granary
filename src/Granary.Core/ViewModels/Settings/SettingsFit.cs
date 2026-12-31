namespace Granary.Core.ViewModels.Settings;

/// <summary>
/// What stands side by side on a settings page, by the room there is. A group follows the web's SettingsGroup: its title has
/// a column beside the rows only in a section at least 52 rem wide, and stands above them in a narrower one. The web asks the
/// window's width for a row (SettingRow); Granary asks the row itself, whose control may be a switch or a whole path.
/// </summary>
public static class SettingsFit
{
    /// <summary>The section's width from which a group's title stands beside its rows.</summary>
    public const double GroupBesideFrom = 832;

    /// <summary>The width of the title's column.</summary>
    public const double GroupTitleWidth = 256;

    /// <summary>The air between that column and the rows.</summary>
    public const double GroupColumnGap = 48;

    /// <summary>The air between a title and the rows under it.</summary>
    public const double GroupRowGap = 16;

    /// <summary>The air between a row's text and the control beside it.</summary>
    public const double RowColumnGap = 24;

    /// <summary>The air between a row's text and the control under it.</summary>
    public const double RowGap = 12;

    /// <summary>What a row's text keeps beside its control; below that it breaks after every word or two.</summary>
    public const double LeastTextWidth = 200;

    public static bool IsGroupBeside(double width) => width >= GroupBesideFrom;

    /// <param name="width">The row's width.</param>
    /// <param name="text">The width of the row's text on one line; a short one needs no more.</param>
    /// <param name="control">The control's width.</param>
    /// <param name="least">What the text keeps in this row, such as a box to type in that gets no narrower.</param>
    public static bool IsRowBeside(double width, double text, double control, double least = LeastTextWidth) =>
        width - RowColumnGap - control >= Math.Min(text, least);
}
