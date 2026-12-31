using System.Text.RegularExpressions;
using Granary.Tests.Browse;

namespace Granary.Tests.Playback;

/// <summary>Markup that compiles and then fails as its page opens: the player closed with it.</summary>
public sealed partial class PlayerMarkupTests
{
    // Bound with the same arguments in two places, the function runs once, and one shape cannot belong to two icons.
    [Fact]
    public void NoMarkup_BindsAnIconsShape()
    {
        var found = Markup().Where(file => file.Text.Contains("HudIcons.Draw", StringComparison.Ordinal)).Select(file => file.Name);

        Assert.Empty(found);
    }

    // The compiler gives an attached property of an internal type no setter.
    [Fact]
    public void AnAttachedPropertySetInMarkup_BelongsToAPublicType()
    {
        var set = Markup().SelectMany(file => AttachedProperty().Matches(file.Text).Select(match => match.Groups["type"].Value)).ToHashSet();
        var hidden = RepositoryFiles.Under("src/Granary.App", "*.cs")
            .SelectMany(file => InternalType().Matches(File.ReadAllText(file)).Select(match => match.Groups["type"].Value))
            .ToHashSet();

        Assert.Contains("PlayerRail", set);
        Assert.Empty(set.Intersect(hidden));
    }

    private static IEnumerable<(string Name, string Text)> Markup() =>
        RepositoryFiles.Under("src/Granary.App", "*.xaml").Select(file => (RepositoryFiles.Relative(file), File.ReadAllText(file)));

    [GeneratedRegex("""\s\w+:(?<type>\w+)\.\w+="[^"]*""")]
    private static partial Regex AttachedProperty();

    [GeneratedRegex(@"^internal (?:\w+ )*class (?<type>\w+)", RegexOptions.Multiline)]
    private static partial Regex InternalType();
}
