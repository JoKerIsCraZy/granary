namespace Granary.Core.Navigation;

/// <summary>How a page's header lays its title and its buttons, as the web's <c>PageHeader</c> (<c>flex-wrap</c>).</summary>
public static class PageHeaderLayout
{
    /// <summary>The room between the title and the buttons beside it.</summary>
    public const double ColumnGap = 24;

    /// <summary>The room between the title and the buttons under it.</summary>
    public const double RowGap = 12;

    /// <summary>
    /// Whether the buttons go under the title: when both do not fit side by side, the title on one line. Without a title
    /// or without buttons there is nothing to put under the other.
    /// </summary>
    public static bool Wraps(double width, double title, double buttons) =>
        title > 0 && buttons > 0 && title + ColumnGap + buttons > width;
}
