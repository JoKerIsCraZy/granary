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
    // taken off "its parent" after the clearing, it stays there, and adding it to another panel ends the app. What is drawn
    // again gets a panel of its own instead, or leaves its parent before the clearing.
    [Fact]
    public void NoElementIsAskedForItsParentAfterTheClearing()
    {
        var found = RepositoryFiles.Under("src/Granary.App", "*.cs")
            .Where(file => TakenOffItsParentTooLate().IsMatch(File.ReadAllText(file)))
            .Select(RepositoryFiles.Relative)
            .ToList();

        Assert.Empty(found);
    }

    [Theory]
    [InlineData("host.Children.Clear();\nif (form.Content.Parent is Panel parent)\n{\n    parent.Children.Remove(form.Content);\n}", true)]
    [InlineData("host.Children.Clear();\nvar old = _menu.Parent as Grid;\nold?.Children.Remove(_menu);", true)]
    [InlineData("host.Children.Clear();\nvar parent = _menu.Parent;\nif (parent is Grid old) { old.Children.Remove(_menu); }", true)]
    [InlineData("if (_menu.Parent is Grid old) { old.Children.Remove(_menu); }\nhost.Children.Clear();", false)]
    [InlineData("host.Children.Clear();\nif (key.Parent is Grid row)\n{\n    rows.Children.Remove(row);\n}", false)]
    [InlineData("host.Children.Clear();\n    }\n\n    void Next()\n    {\n        ((Grid)_menu.Parent).Children.Remove(_menu);", false)]
    public void AnElementAskedForItsParentAfterTheClearing_IsFound(string code, bool isFound)
    {
        Assert.Equal(isFound, TakenOffItsParentTooLate().IsMatch(code));
    }

    // Within one method: a line that closes one ends the look.
    [GeneratedRegex(@"\.Children\.Clear\(\)(?:(?!\n    \}).)*?(?<![\w.])([\w.]+)\.Parent\b(?:(?!\n    \}).)*?\.Children\.Remove\(\1\)", RegexOptions.Singleline)]
    private static partial Regex TakenOffItsParentTooLate();

    [GeneratedRegex(@"<InfoBar\s[^>]*>")]
    private static partial Regex InfoBar();
}
