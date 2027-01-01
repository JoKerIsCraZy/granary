namespace Granary.Tests.Admin;

/// <summary>Every icon the app's markup and its admin pages name has a shape.</summary>
public sealed class IconShapeTests
{
    private static readonly IReadOnlySet<string> Shapes = IconShapes.Drawn();

    [Fact]
    public void EveryIconInMarkup_HasAShape() => AssertDrawn("src/Granary.App", "*.xaml", IconShapes.InMarkup);

    [Fact]
    public void EveryIconAnAdminPageBuilds_HasAShape() => AssertDrawn("src/Granary.App/Views/Admin", "*.cs", IconShapes.InCode);

    [Fact]
    public void AnIconsName_IsFoundHoweverItIsHandedOver()
    {
        const string code = """
            AdminIcon.Put(Action("Refused", T("one.two"), style: "AdminGhostButtonStyle"), open ? "ChevronUp" : "ChevronDown", T("Text"), 12);
            Action(T("x"), () => Run("Inner"), icon: scans == 0 ? "RefreshCw" : "SquareFilled", iconSize: 12);
            AdminIcon.Line("Search", Label("Hidden"), 14, Paint("SiloMutedBrush"));
            """;

        Assert.Equal(["ChevronUp", "ChevronDown", "RefreshCw", "SquareFilled", "Search"], IconShapes.InCode(code));
        Assert.Equal(["Info"], IconShapes.InMarkup("""<controls:IconLine Size="16" Shape="Info" /><controls:HudIcon Shape="{x:Bind Icon}" />"""));
    }

    private static void AssertDrawn(string folder, string pattern, Func<string, IEnumerable<string>> names)
    {
        var asked = RepositoryFiles.Under(folder, pattern)
            .SelectMany(file => names(File.ReadAllText(file)).Select(name => (File: RepositoryFiles.Relative(file), Name: name))).ToList();

        Assert.NotEmpty(asked);
        Assert.All(asked, icon => Assert.True(Shapes.Contains(icon.Name), $"{icon.File}: HudIcons has no {icon.Name}"));
    }
}
