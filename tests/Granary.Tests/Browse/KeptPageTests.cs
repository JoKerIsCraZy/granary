using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Granary.Tests.Browse;

/// <summary>
/// Home and the library stay in the window and are only hidden while another page shows (<c>Views/PageStop.cs</c>): the frame
/// stops at an empty page in their place. What the frame calls on a page of its own never comes to them.
/// </summary>
public sealed partial class KeptPageTests
{
    [Fact]
    public void AKeptPage_TakesNothingFromTheFrame()
    {
        var kept = Kept();
        string routes = File.ReadAllText(RepositoryFiles.Under("src/Granary.App/Services", "NavigationService.cs").Single());

        Assert.Equal(new() { ["HomeStop"] = "HomePage", ["LibraryStop"] = "LibraryPage" }, kept);
        Assert.Contains("[AppRoute.Home] = typeof(HomeStop)", routes, StringComparison.Ordinal);
        Assert.Contains("[AppRoute.Library] = typeof(LibraryStop)", routes, StringComparison.Ordinal);
        foreach (var (stop, page) in kept)
        {
            // The frame goes to the stop and keeps that one stop, so the page beside it is made once.
            Assert.DoesNotContain($"typeof({page})", routes, StringComparison.Ordinal);
            Assert.Equal("Required", Markup(stop).Attribute("NavigationCacheMode")?.Value);
            string code = Code(page);
            Assert.Contains("IKeptPage", code, StringComparison.Ordinal);
            // Neither is ever called on a page outside the frame, whose Frame is null.
            Assert.DoesNotMatch(FramesOwn(), code);
        }
    }

    [Theory]
    [InlineData("protected override void OnNavigatedTo(NavigationEventArgs e)", true)]
    [InlineData("protected override async void OnNavigatedFrom(NavigationEventArgs e)", true)]
    [InlineData("var root = Frame?.XamlRoot;", true)]
    [InlineData("public void Arrive(NavigationMode mode, object? parameter, XamlRoot? window)", false)]
    [InlineData("(window ?? XamlRoot)?.RasterizationScale", false)]
    public void WhatOnlyTheFrameGives_IsFound(string code, bool isFound) => Assert.Equal(isFound, FramesOwn().IsMatch(code));

    // Each stop with the page it stands for.
    private static Dictionary<string, string> Kept() => RepositoryFiles.Under("src/Granary.App/Views", "*Stop.xaml.cs")
        .Select(file => (Stop: Path.GetFileName(file)[..^".xaml.cs".Length], Page: Made().Match(File.ReadAllText(file)).Groups["page"].Value))
        .ToDictionary(pair => pair.Stop, pair => pair.Page);

    private static XElement Markup(string name) =>
        XDocument.Load(RepositoryFiles.Under("src/Granary.App/Views", $"{name}.xaml").Single()).Root!;

    private static string Code(string page) => string.Concat(RepositoryFiles.Under("src/Granary.App/Views", $"{page}*.cs")
        .Where(file => Path.GetFileName(file).StartsWith($"{page}.", StringComparison.Ordinal)).Select(File.ReadAllText));

    [GeneratedRegex(@"Page Make\(\) => new (?<page>\w+)\(")]
    private static partial Regex Made();

    [GeneratedRegex(@"override (async )?void OnNavigat|(?<![\w.])Frame\??\.")]
    private static partial Regex FramesOwn();
}
