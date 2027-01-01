using System.Text.RegularExpressions;

namespace Granary.Tests.Admin;

/// <summary>What every admin page shares, read from the app's markup.</summary>
public sealed partial class AdminMarkupTests
{
    [Fact]
    public void AClosedNotice_TakesNoRoomOnAnAdminPage()
    {
        var bars = RepositoryFiles.Under("src/Granary.App/Views/Admin", "*.xaml")
            .SelectMany(file => InfoBar().Matches(File.ReadAllText(file)).Select(bar => (File: RepositoryFiles.Relative(file), Markup: bar.Value)))
            .ToList();

        Assert.NotEmpty(bars);
        Assert.All(bars, bar => Assert.True(bar.Markup.Contains("Visibility=", StringComparison.Ordinal),
            $"{bar.File}: a closed InfoBar keeps its slot in the page's spacing; bind its Visibility too."));
    }

    [Theory]
    [InlineData("AdminPage.xaml")]
    [InlineData("SettingsPage.xaml")]
    public void APagesTextWithoutAFontOfItsOwn_IsInSilosFont(string page)
    {
        string markup = File.ReadAllText(Path.Combine(RepositoryFiles.Root, "src/Granary.App/Views", page));

        Assert.Contains("<ContentControl x:Name=\"PageHost\" FontFamily=\"{StaticResource SiloFontRegular}\"", markup, StringComparison.Ordinal);
    }

    // An element whose panel was cleared away with what was around it says it has no parent, and still belongs to that panel:
    // taken off "its parent" then, it stays there, and adding it to another panel ends the app. What is drawn again gets a
    // panel of its own instead.
    [Fact]
    public void NoElementIsMovedByAskingForItsParent()
    {
        var found = RepositoryFiles.Under("src/Granary.App", "*.cs")
            .Where(file => TakenOffItsParent().IsMatch(File.ReadAllText(file)))
            .Select(RepositoryFiles.Relative)
            .ToList();

        Assert.Empty(found);
    }

    [Theory]
    [InlineData("if (form.Content.Parent is Panel parent)\n{\n    parent.Children.Remove(form.Content);\n}", true)]
    [InlineData("if (_menu.Parent is Grid old) { old.Children.Remove(_menu); }", true)]
    [InlineData("if (key.Parent is Grid row)\n{\n    rows.Children.Remove(row);\n}", false)]
    public void AnElementTakenOffItsParent_IsFound(string code, bool isFound)
    {
        Assert.Equal(isFound, TakenOffItsParent().IsMatch(code));
    }

    [GeneratedRegex(@"([\w.]+)\.Parent\s+is\s+\w+\s+(\w+)\s*\)\s*\{?\s*\2\.Children\.Remove\(\1\)")]
    private static partial Regex TakenOffItsParent();

    [GeneratedRegex(@"<InfoBar\s[^>]*>")]
    private static partial Regex InfoBar();
}
