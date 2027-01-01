using System.Text.RegularExpressions;

namespace Granary.Tests.Admin;

/// <summary>
/// The app's icons, read from its source: the shapes it has and the names its markup and its admin pages ask for. Neither the
/// compiler nor a view model's test notices a name without a shape: the page throws as it opens.
/// </summary>
internal static partial class IconShapes
{
    /// <summary>The shapes of <c>HudIcons</c>.</summary>
    public static IReadOnlySet<string> Drawn() => RepositoryFiles.Under("src/Granary.App/Controls", "HudIcons*.cs")
        .SelectMany(file => Entry().Matches(File.ReadAllText(file))).Select(match => match.Groups[1].Value).ToHashSet(StringComparer.Ordinal);

    /// <summary>The names a file's markup gives a <c>HudIcon</c> or an <c>IconLine</c>.</summary>
    public static IEnumerable<string> InMarkup(string markup) => MarkupShape().Matches(markup).Select(match => match.Groups[1].Value);

    /// <summary>The names a file's code hands to <c>AdminIcon</c> or to an <c>icon:</c> of a button's helper, either side of a choice.</summary>
    public static IEnumerable<string> InCode(string code) =>
        Call().Matches(code).SelectMany(match => Names(Arguments(code, match.Index + match.Length)));

    // What stands up to the bracket or the comma that ends the arguments, without what nested calls take.
    private static string Arguments(string code, int start)
    {
        var text = new System.Text.StringBuilder();
        int depth = 0;
        bool quoted = false;
        for (int i = start; i < code.Length; i++)
        {
            char c = code[i];
            quoted ^= c == '"' && code[i - 1] != '\\';
            if (!quoted && c is ')' or ']')
            {
                depth--;
            }
            if (depth < 0)
            {
                break;
            }
            if (depth == 0)
            {
                text.Append(c);
            }
            if (!quoted && c is '(' or '[')
            {
                depth++;
            }
        }
        return text.ToString();
    }

    private static IEnumerable<string> Names(string arguments) => Name().Matches(arguments).Select(match => match.Groups[1].Value)
        .Where(name => !name.EndsWith("Style", StringComparison.Ordinal) && !name.EndsWith("Brush", StringComparison.Ordinal));

    [GeneratedRegex("""\["(\w+)"\]\s*=""")]
    private static partial Regex Entry();

    [GeneratedRegex("""<controls:(?:HudIcon|IconLine)\s[^>]*?\bShape="(\w+)["]""")]
    private static partial Regex MarkupShape();

    [GeneratedRegex("""\bAdminIcon\.\w+(?:<\w+>)?\(|\bicon:""")]
    private static partial Regex Call();

    [GeneratedRegex("""["]([A-Z]\w+)["]""")]
    private static partial Regex Name();
}
