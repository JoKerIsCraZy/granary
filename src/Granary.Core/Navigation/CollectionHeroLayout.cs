namespace Granary.Core.Navigation;

/// <summary>The sizes of a collection page's head, as the web's <c>CollectionPageHero</c>.</summary>
public static class CollectionHeroLayout
{
    /// <summary>How far the backdrop runs on under the head, behind the menus: the web's <c>-bottom-24</c>.</summary>
    public const double BackdropBelow = 96;

    /// <summary>
    /// The least height of the head on a page <paramref name="pageHeight"/> high: over a backdrop 30 % of it, between 208 and
    /// 352 px, so the picture has room above the title; without one only what the text needs.
    /// </summary>
    public static double MinHeight(double pageHeight, bool hasBackdrop) =>
        hasBackdrop ? Math.Clamp(double.IsFinite(pageHeight) ? pageHeight * 0.3 : 0, 208, 352) : 0;
}
