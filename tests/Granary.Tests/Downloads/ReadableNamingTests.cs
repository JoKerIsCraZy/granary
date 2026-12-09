using Granary.Core.Downloads;

namespace Granary.Tests.Downloads;

/// <summary>The names in the Readable folder: a title as Windows can keep it, and the movie and episode names made from it.</summary>
public sealed class ReadableNamingTests
{
    [Theory]
    [InlineData("Heat", "Heat")]
    [InlineData("Star Wars: A New Hope", "Star Wars - A New Hope")]
    [InlineData("10:30", "10-30")]
    [InlineData("AC/DC \\ Live | Tour", "AC-DC - Live - Tour")]
    [InlineData("What If...?", "What If")]
    [InlineData("The \"Best\" <Show> *Ever*", "The 'Best' Show Ever")]
    [InlineData("  Spaces   inside  ", "Spaces inside")]
    [InlineData("Trailing dots. . .", "Trailing dots")]
    [InlineData("Tab\tand\nnewline", "Tab and newline")]
    [InlineData("Amélie", "Amélie")]
    public void ATitle_KeepsWhatWindowsAllows(string title, string expected) =>
        Assert.Equal(expected, ReadableNaming.Clean(title));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("?*")]
    [InlineData(".")]
    [InlineData("..")]
    public void ATitleWithNothingLeft_IsUntitled(string? title) =>
        Assert.Equal("Untitled", ReadableNaming.Clean(title));

    [Theory]
    [InlineData("CON", "_CON")]
    [InlineData("nul", "_nul")]
    [InlineData("Com1.Part", "_Com1.Part")]
    [InlineData("Console", "Console")]
    [InlineData("COM\u00B9", "_COM\u00B9")]
    [InlineData("CONIN$", "_CONIN$")]
    public void ADeviceName_IsSetApart(string title, string expected) =>
        Assert.Equal(expected, ReadableNaming.Clean(title));

    [Fact]
    public void ALongTitle_IsCut_WithoutTrailingSpace()
    {
        string title = new string('a', 99) + " " + new string('b', 50);

        string clean = ReadableNaming.Clean(title);

        Assert.Equal(new string('a', 99), clean);
    }

    [Fact]
    public void ACut_NeverSplitsACharacter()
    {
        // An emoji is two UTF-16 units: a cut through its middle would leave half of it.
        string title = new string('a', 99) + "\U0001F600" + "tail";

        string clean = ReadableNaming.Clean(title);

        Assert.Equal(new string('a', 99), clean);
    }

    [Theory]
    [InlineData("Heat", 1995, "Heat (1995)")]
    [InlineData("Heat", null, "Heat")]
    [InlineData("Heat", 0, "Heat")]
    public void AMovie_IsItsTitleAndYear(string title, int? year, string expected) =>
        Assert.Equal(expected, ReadableNaming.Movie(title, year));

    [Theory]
    [InlineData(1, 2, "Cat's in the Bag", "S01E02 - Cat's in the Bag")]
    [InlineData(10, 112, "Long Run", "S10E112 - Long Run")]
    [InlineData(null, 5, "Pilot", "E05 - Pilot")]
    [InlineData(2, null, "Special", "Special")]
    [InlineData(1, 3, "", "S01E03")]
    public void AnEpisode_IsItsNumberAndTitle(int? season, int? episode, string title, string expected) =>
        Assert.Equal(expected, ReadableNaming.Episode(season, episode, title));

    [Theory]
    [InlineData(1, "Season 01")]
    [InlineData(0, "Season 00")]
    [InlineData(12, "Season 12")]
    public void ASeasonFolder_HasTwoDigits(int season, string expected) =>
        Assert.Equal(expected, ReadableNaming.Season(season));

    [Fact]
    public void AClash_IsNumbered() => Assert.Equal("Heat (1995) (2)", ReadableNaming.Numbered("Heat (1995)", 2));
}
