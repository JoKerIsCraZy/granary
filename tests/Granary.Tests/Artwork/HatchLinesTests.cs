using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Granary.Core.Artwork;

namespace Granary.Tests.Artwork;

/// <summary>The slanting lines over what is not there, where CSS's <c>repeating-linear-gradient(135deg, …)</c> has them.</summary>
public sealed partial class HatchLinesTests
{
    // An upcoming episode's 2 of 10 px, and the last of 10 px on a channel's card with nothing on.
    [Theory]
    [InlineData(348, 196, 0, 2, 10)]
    [InlineData(220, 124, 0, 2, 10)]
    [InlineData(271.5, 152.7, 9, 10, 10)]
    public void TheLines_CoverWhatTheWebsGradientDoes(double width, double height, double from, double to, double period)
    {
        var lines = HatchLines.Of(width, height, from, to, period);

        for (double y = 0.5; y < height; y++)
        {
            for (double x = 0.5; x < width; x++)
            {
                double along = (x + y) / Math.Sqrt(2) % period;
                // A point at a line's very edge may fall on either side of it.
                if (Math.Abs(along - from) < 0.01 || Math.Abs(along - to) < 0.01)
                {
                    continue;
                }
                bool isCovered = lines.Any(line => Covers(line, x, y, to - from));
                Assert.True(isCovered == (along > from && along < to), $"{x}, {y}");
            }
        }
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(100, 0)]
    [InlineData(double.PositiveInfinity, 100)]
    [InlineData(100, double.NaN)]
    public void WithoutASize_ThereAreNone(double width, double height)
    {
        Assert.Empty(HatchLines.Of(width, height, 0, 2, 10));
    }

    // One shape read from text, rather than an object for each line: the guide draws thousands of them.
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public void AsAShape_TheLinesAreTheSame_InEveryLanguage(string language)
    {
        var lines = HatchLines.Of(271.5, 152.7, 9, 10, 10);
        var before = CultureInfo.CurrentCulture;
        string shape;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(language);
            shape = HatchLines.ToShape(lines);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }

        Assert.Matches("^(M[-0-9.]+,[-0-9.]+L[-0-9.]+,[-0-9.]+)+$", shape);
        var numbers = Number().Matches(shape).Select(number => double.Parse(number.Value, CultureInfo.InvariantCulture)).ToList();
        var expected = lines.SelectMany(line => new[] { line.X1, line.Y1, line.X2, line.Y2 }).ToList();
        Assert.Equal(expected.Count, numbers.Count);
        Assert.All(expected.Zip(numbers), pair => Assert.Equal(pair.First, pair.Second, 0.001));
    }

    [Theory]
    [InlineData(double.NegativeInfinity, 2, 10)]
    [InlineData(double.NaN, 2, 10)]
    [InlineData(-1, 1, 10)]
    [InlineData(2, 2, 10)]
    [InlineData(0, 12, 10)]
    [InlineData(0, 1e-300, 1e-300)]
    [InlineData(0, 2, double.NaN)]
    [InlineData(0, 2, double.PositiveInfinity)]
    [InlineData(0, double.PositiveInfinity, double.PositiveInfinity)]
    public void LinesThatMakeNoPattern_AreNone(double from, double to, double period)
    {
        Assert.Empty(HatchLines.Of(348, 196, from, to, period));
    }

    /// <summary>
    /// WinUI draws what lies over a gradient that repeats at half its strength: an upcoming episode's date could hardly be
    /// read. Markup uses <c>HatchPattern</c> instead.
    /// </summary>
    [Fact]
    public void NoMarkup_RepeatsAGradient()
    {
        var found = RepositoryFiles.Under("src/Granary.App", "*.xaml")
            .Where(file => XDocument.Load(file).Descendants().Attributes("SpreadMethod").Any(mode => mode.Value != "Pad"))
            .Select(RepositoryFiles.Relative)
            .ToList();

        Assert.Empty(found);
    }

    [Fact]
    public void NoCode_RepeatsAGradient()
    {
        var found = RepositoryFiles.Under("src/Granary.App", "*.cs")
            .Where(file => Repeat().IsMatch(File.ReadAllText(file)))
            .Select(RepositoryFiles.Relative)
            .ToList();

        Assert.Empty(found);
    }

    [GeneratedRegex(@"GradientSpreadMethod\.(Repeat|Reflect)")]
    private static partial Regex Repeat();

    [GeneratedRegex("-?[0-9.]+")]
    private static partial Regex Number();

    private static bool Covers(HatchLine line, double x, double y, double thickness)
    {
        double length = Math.Sqrt(Math.Pow(line.X2 - line.X1, 2) + Math.Pow(line.Y2 - line.Y1, 2));
        double along = (((x - line.X1) * (line.X2 - line.X1)) + ((y - line.Y1) * (line.Y2 - line.Y1))) / length;
        double away = Math.Abs(((x - line.X1) * (line.Y2 - line.Y1)) - ((y - line.Y1) * (line.X2 - line.X1))) / length;
        return along >= 0 && along <= length && away < thickness / 2;
    }
}
