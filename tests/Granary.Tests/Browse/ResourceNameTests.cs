using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Granary.Tests.Browse;

/// <summary>
/// Every style, brush and other resource is defined where it is looked up. Neither the compiler nor a view model's test notices
/// one that is not: the page throws as it opens. Markup finds what its own file defines or merges and what <c>App.xaml</c>
/// merges; <c>Application.Current.Resources</c> finds only the latter, not what a page merges for itself.
/// </summary>
public sealed partial class ResourceNameTests
{
    private const string App = "src/Granary.App/";
    private static readonly XName Key = XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml");

    // What the app takes from WinUI itself. Any other name nobody defines is one of the app's that is gone.
    private static readonly HashSet<string> WinUI =
    [
        "AccentButtonStyle", "BodyStrongTextBlockStyle", "CaptionTextBlockStyle", "DefaultAutoSuggestBoxStyle", "DefaultButtonStyle",
        "DefaultContentDialogStyle", "DefaultGridViewItemStyle", "DefaultListViewItemStyle", "DefaultPasswordBoxStyle",
        "DefaultTextBoxStyle", "DefaultToggleSwitchStyle", "SystemFillColorCriticalBrush", "TitleLargeTextBlockStyle", "TitleTextBlockStyle",
    ];

    [Fact]
    public void EveryResourceMarkupNames_IsInReachOfItsFile()
    {
        var files = new Dictionaries(Read("*.xaml"));

        AssertNone(files.MissingInMarkup());
    }

    [Fact]
    public void EveryResourceCodeAsksTheAppFor_IsTheApps()
    {
        var files = new Dictionaries(Read("*.xaml"));

        AssertNone(files.MissingInCode(Read("*.cs")));
    }

    [Fact]
    public void AStyleOnlyAnotherPageMerges_IsFoundMissing()
    {
        var files = new Dictionaries(Sample("""<TextBlock Style="{StaticResource PageTitle}" Foreground="{StaticResource Accent}" FontSize="{ThemeResource Gone}" />"""));

        Assert.Equal(["src/Granary.App/Views/B.xaml: Gone", "src/Granary.App/Views/B.xaml: PageTitle"], files.MissingInMarkup());
    }

    [Fact]
    public void AStyleADictionaryBuildsOn_IsFoundMissing()
    {
        var markup = Sample("""<Button Style="{StaticResource DefaultButtonStyle}" />""");
        markup["src/Granary.App/Themes/Look.xaml"] = markup["src/Granary.App/Themes/Look.xaml"]
            .Replace("</ResourceDictionary>", """<Style x:Key="Big" BasedOn="{StaticResource PageTitle}" /></ResourceDictionary>""", StringComparison.Ordinal);

        Assert.Equal(["src/Granary.App/Themes/Look.xaml: PageTitle"], new Dictionaries(markup).MissingInMarkup());
    }

    [Fact]
    public void ABrushAskedOfTheApp_IsFoundMissing_AlsoThroughAHelper()
    {
        var files = new Dictionaries(Sample("<Grid />"));
        var code = new Dictionary<string, string>
        {
            ["src/Granary.App/Views/A.xaml.cs"] = """
                private static Brush Paint(string key) => (Brush)Application.Current.Resources[key];
                private Style Own => (Style)Resources["PageTitle"];
                """,
            ["src/Granary.App/Views/A.Rows.cs"] = """Paint(state == "open" ? "Accent" : "PageTitle");""",
            ["src/Granary.App/Views/B.xaml.cs"] = """Application.Current.Resources["PageTitle"]; Paint("PageTitle");""",
        };

        Assert.Equal(["src/Granary.App/Views/A.Rows.cs: PageTitle", "src/Granary.App/Views/B.xaml.cs: PageTitle"], files.MissingInCode(code));
    }

    [Fact]
    public void ANameWithASmallLetter_IsAResourceWhereADictionaryHasIt()
    {
        var markup = Sample("<Grid />");
        markup["src/Granary.App/Themes/Pages.xaml"] = markup["src/Granary.App/Themes/Pages.xaml"].Replace("PageTitle", "pageTitle", StringComparison.Ordinal);
        var code = new Dictionary<string, string> { ["src/Granary.App/Views/B.xaml.cs"] = """Application.Current.Resources[on == "open" ? "Accent" : "pageTitle"];""" };

        Assert.Equal(["src/Granary.App/Views/B.xaml.cs: pageTitle"], new Dictionaries(markup).MissingInCode(code));
    }

    // xUnit shortens the names of a list that should be empty.
    private static void AssertNone(List<string> missing) => Assert.True(missing.Count == 0, string.Join(Environment.NewLine, missing));

    private static Dictionary<string, string> Read(string pattern) =>
        RepositoryFiles.Under("src/Granary.App", pattern).ToDictionary(RepositoryFiles.Relative, File.ReadAllText);

    // Page A merges a dictionary the app does not; page B shows the body.
    private static Dictionary<string, string> Sample(string body)
    {
        const string Names = "xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"";
        return new()
        {
            ["src/Granary.App/App.xaml"] = $"""<ResourceDictionary {Names}><ResourceDictionary Source="ms-appx:///Themes/Look.xaml" /></ResourceDictionary>""",
            ["src/Granary.App/Themes/Look.xaml"] = $"""<ResourceDictionary {Names}><SolidColorBrush x:Key="Accent" /></ResourceDictionary>""",
            ["src/Granary.App/Themes/Pages.xaml"] = $"""<ResourceDictionary {Names}><Style x:Key="PageTitle" /></ResourceDictionary>""",
            ["src/Granary.App/Views/A.xaml"] = $$"""<Page {{Names}}><ResourceDictionary Source="ms-appx:///Themes/Pages.xaml" /><TextBlock Style="{StaticResource PageTitle}" /></Page>""",
            ["src/Granary.App/Views/B.xaml"] = $"<Page {Names}>{body}</Page>",
        };
    }

    [GeneratedRegex(@"\{(?:StaticResource|ThemeResource)\s+(?:ResourceKey=)?(\w+)\s*\}")]
    private static partial Regex MarkupLookup();

    [GeneratedRegex(@"Application\.Current\.Resources\[([^\]]*)\]")]
    private static partial Regex AppLookup();

    // private static Brush Paint(string key) => (Brush)Application.Current.Resources[key];
    [GeneratedRegex(@"\b(\w+)\(string (\w+)\)\s*=>\s*\([\w.<>]+\)Application\.Current\.Resources\[\2\]")]
    private static partial Regex Helper();

    // A whole name; "SiloFont" + weight is put together as the page runs and not checked.
    [GeneratedRegex("\"([A-Za-z]\\w*)\"(?!\\s*\\+)")]
    private static partial Regex Quoted();

    // The app's markup by path.
    private sealed class Dictionaries
    {
        private readonly Dictionary<string, (HashSet<string> Names, string[] Merges, string[] Uses)> _files;
        private readonly HashSet<string> _app;

        public Dictionaries(IReadOnlyDictionary<string, string> markup)
        {
            _files = markup.ToDictionary(file => file.Key, file => Read(XDocument.Parse(file.Value)));
            _app = [.. Reach(App + "App.xaml"), .. WinUI];
        }

        public List<string> MissingInMarkup() =>
        [
            .. from file in _files
               let reach = Reach(file.Key)
               from name in file.Value.Uses.Distinct()
               where !reach.Contains(name) && !_app.Contains(name)
               orderby file.Key, name
               select $"{file.Key}: {name}",
        ];

        public List<string> MissingInCode(IReadOnlyDictionary<string, string> code) =>
        [
            .. from type in code.GroupBy(file => file.Key[..(file.Key.LastIndexOf('/') + 1)] + file.Key.Split('/')[^1].Split('.')[0])
               let helpers = type.SelectMany(file => Helper().Matches(file.Value)).Select(match => match.Groups[1].Value).Distinct().ToArray()
               from file in type
               from name in Asked(file.Value, helpers).Distinct()
               where IsResource(name) && !_app.Contains(name)
               orderby file.Key, name
               select $"{file.Key}: {name}",
        ];

        // A lookup's brackets can hold other words, as in state == "open" ? … : …; the app writes its resources with a capital.
        private bool IsResource(string name) => char.IsUpper(name[0]) || _files.Values.Any(file => file.Names.Contains(name));

        private static IEnumerable<string> Asked(string code, string[] helpers)
        {
            var calls = AppLookup().Matches(code).Concat(helpers.SelectMany(helper => Regex.Matches(code, $@"\b{helper}\(([^()]*)\)")));
            return calls.SelectMany(call => Quoted().Matches(call.Groups[1].Value)).Select(match => match.Groups[1].Value);
        }

        private HashSet<string> Reach(string path)
        {
            var names = new HashSet<string>();
            var seen = new HashSet<string>();
            var open = new Queue<string>([path]);
            while (open.TryDequeue(out string? next))
            {
                if (seen.Add(next) && _files.TryGetValue(next, out var file))
                {
                    names.UnionWith(file.Names);
                    Array.ForEach(file.Merges, open.Enqueue);
                }
            }
            return names;
        }

        private static (HashSet<string> Names, string[] Merges, string[] Uses) Read(XDocument document)
        {
            var elements = document.Descendants().ToArray();
            return (
                [.. elements.Select(element => element.Attribute(Key)?.Value).OfType<string>()],
                [.. elements.Where(element => element.Name.LocalName == "ResourceDictionary")
                    .Select(element => element.Attribute("Source")?.Value).OfType<string>().Select(source => source.Replace("ms-appx:///", App, StringComparison.Ordinal))],
                [.. elements.SelectMany(element => element.Attributes()).SelectMany(attribute => MarkupLookup().Matches(attribute.Value)).Select(match => match.Groups[1].Value)]);
        }
    }
}
