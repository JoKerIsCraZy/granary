using System.Text.RegularExpressions;

namespace Granary.Tests.Browse;

/// <summary>
/// A row's arrows and its wheel never scroll past its ends. A <c>ScrollView</c> takes <c>ScrollBy</c> past them, shows an empty
/// gap for about a second and springs back, as the seasons of a long series did; so a row scrolls with <c>ScrollTo</c>, to a
/// place clamped to what there is.
/// </summary>
public sealed partial class RowScrollTests
{
    [Fact]
    public void NoRow_ScrollsByADistance()
    {
        var found = RepositoryFiles.Under("src/Granary.App", "*.cs")
            .Where(file => ScrollsByDistance().IsMatch(File.ReadAllText(file)))
            .Select(RepositoryFiles.Relative)
            .ToList();

        Assert.Empty(found);
    }

    [Theory]
    [InlineData("Scroller.ScrollBy(Scroller.ViewportWidth * PageShare, 0);", true)]
    [InlineData("row.ScrollBy(step, 0);", true)]
    [InlineData("guide.ScrollBy(right, -up);", false)]
    [InlineData("private void ScrollBy(int direction) => RowBleed.Page(Scroller, Tiles, Bleed, direction);", false)]
    public void AScrollByADistance_IsFound(string code, bool isFound) => Assert.Equal(isFound, ScrollsByDistance().IsMatch(code));

    // The Live TV guide has a method of that name, which keeps to its own ends.
    [GeneratedRegex(@"(?i)(scroller|row)\.ScrollBy\(")]
    private static partial Regex ScrollsByDistance();
}
