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

    [GeneratedRegex(@"<InfoBar\s[^>]*>")]
    private static partial Regex InfoBar();
}
