using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Granary.Tests.Browse;

/// <summary>
/// A page that shows a view model which lives as long as the app stops its bindings when the viewer leaves. They listen to that
/// view model, which so holds whatever else the page shows: Settings' search leads back to its page, so every Settings page
/// ever opened stayed in memory, and each full collection walked them all.
/// </summary>
public sealed partial class LeftPageTests
{
    private const string Shared = "Sidebar = App.Services.GetRequiredService<SidebarViewModel>(); public SidebarViewModel Sidebar { get; }";

    [Fact]
    public void APageBoundToALastingViewModel_StopsItsBindings()
    {
        var lasting = Lasting();
        var found = new List<string>();
        foreach (string markup in RepositoryFiles.Under("src/Granary.App/Views", "*.xaml"))
        {
            var root = XDocument.Load(markup).Root!;
            // A page the frame keeps is shown again and needs its bindings.
            if (root.Name.LocalName != "Page" || root.Attribute("NavigationCacheMode") is not null)
            {
                continue;
            }
            string name = Path.GetFileNameWithoutExtension(markup);
            string code = string.Concat(RepositoryFiles.Under("src/Granary.App/Views", "*.cs")
                .Where(file => Path.GetFileName(file).StartsWith($"{name}.", StringComparison.Ordinal)).Select(File.ReadAllText));
            // Nor is one the window keeps (Views/PageStop.cs) ever left for good.
            if (!code.Contains("IKeptPage", StringComparison.Ordinal) && BindsTo(File.ReadAllText(markup), code, lasting)
                && !code.Contains("Bindings.StopTracking();", StringComparison.Ordinal))
            {
                found.Add(name);
            }
        }

        Assert.Contains("SidebarViewModel", lasting);
        Assert.Empty(found);
    }

    [Theory]
    [InlineData("Text=\"{x:Bind Sidebar.ProfileName, Mode=OneWay}\"", true)]
    [InlineData("Visibility=\"{x:Bind Shows(Sidebar.Profile), Mode=OneWay}\"", true)]
    [InlineData("Text=\"{x:Bind Sidebar.ProfileName}\"", false)]
    [InlineData("Text=\"{x:Bind Search.Text, Mode=OneWay}\"", false)]
    public void ABindingThatListens_IsFound(string markup, bool isFound) =>
        Assert.Equal(isFound, BindsTo(markup, Shared, ["SidebarViewModel"]));

    [Fact]
    public void AViewModelOfThePagesOwn_IsNotFound() =>
        Assert.False(BindsTo("Text=\"{x:Bind Remote.Name, Mode=OneWay}\"",
            "Remote = ActivatorUtilities.CreateInstance<RemoteIndicatorViewModel>(App.Services); public RemoteIndicatorViewModel Remote { get; }",
            ["RemoteIndicatorViewModel"]));

    // The page takes a lasting view model from the services into a property, and a binding follows it.
    private static bool BindsTo(string markup, string code, IReadOnlyCollection<string> lasting) =>
        Properties().Matches(code)
            .Where(property => lasting.Contains(property.Groups["type"].Value)
                && code.Contains($"GetRequiredService<{property.Groups["type"].Value}>", StringComparison.Ordinal))
            .Any(property => Regex.IsMatch(markup, $@"\{{x:Bind [^}}]*\b{property.Groups["name"].Value}\.[^}}]*Mode=(OneWay|TwoWay)"));

    // The view models the app makes once.
    private static List<string> Lasting() =>
        [.. new[] { "src/Granary.Core", "src/Granary.App" }
            .SelectMany(folder => RepositoryFiles.Under(folder, "*.cs"))
            .Where(file => Path.GetFileName(file) is "CoreServiceCollectionExtensions.cs" or "App.xaml.cs")
            .SelectMany(file => Singletons().Matches(File.ReadAllText(file)).Select(match => match.Groups["type"].Value))];

    [GeneratedRegex(@"AddSingleton<(?<type>\w+ViewModel)>")]
    private static partial Regex Singletons();

    [GeneratedRegex(@"public (?<type>\w+ViewModel) (?<name>\w+) \{ get;")]
    private static partial Regex Properties();
}
