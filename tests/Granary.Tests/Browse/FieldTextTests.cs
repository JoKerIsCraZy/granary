using System.Xml;
using System.Xml.Linq;

namespace Granary.Tests.Browse;

/// <summary>
/// Every one-line field centres its text (<c>Controls/FieldText.cs</c>): WinUI puts it at the top. The app-wide styles reach
/// the fields without a style of their own; a style with a key takes their place, so it says so itself. Equal room above and
/// below keeps the middle the middle.
/// </summary>
public sealed class FieldTextTests
{
    private static readonly string[] Fields = ["TextBox", "PasswordBox", "AutoSuggestBox", "NumberBox"];

    // Granary's own text box (Controls/SearchField.cs): a style for text boxes does not reach it by itself.
    private const string OwnField = "SearchField";

    [Fact]
    public void EveryKindOfField_IsCentredAppWide()
    {
        var theme = XDocument.Load(RepositoryFiles.Under("src/Granary.App/Themes", "Silo.xaml").Single());

        Assert.Equal(Fields.Order(), Styles(theme).Where(style => Key(style) is null && Centres(style)).Select(Target).Order());
    }

    [Fact]
    public void AFieldStyleWithAKey_CentresItsTextToo()
    {
        var missing = Documents().SelectMany(file => Styles(file.Document).Where(style => !Centres(style)).Select(style => $"{file.Name}: {Key(style) ?? Target(style)}"));

        Assert.Empty(missing);
    }

    [Fact]
    public void AFieldOutsideTheAppWideStyles_CentresItsTextItself()
    {
        var missing =
            from file in Documents()
            from field in file.Document.Descendants().Where(IsField)
            let style = (string?)field.Attribute("Style")
            where style is null ? field.Name.LocalName == OwnField : style.StartsWith("{StaticResource Default", StringComparison.Ordinal)
            where (string?)field.Attributes().FirstOrDefault(attribute => attribute.Name.LocalName == "FieldText.IsCentered") != "True"
            select $"{file.Name}:{((IXmlLineInfo)field).LineNumber}";

        Assert.Empty(missing);
    }

    [Fact]
    public void AOneLineField_HasTheSameRoomAboveAndBelow()
    {
        var uneven =
            from file in Documents()
            from element in file.Document.Descendants()
            let padding = IsField(element) && (string?)element.Attribute("AcceptsReturn") != "True" ? (string?)element.Attribute("Padding")
                : Styles(file.Document).Contains(element) ? Value(element, "Padding")
                : element.Name.LocalName == "Thickness" && Key(element) == "TextControlThemePadding" ? element.Value
                : null
            where padding?.Split(',') is [_, var top, _, var bottom] && top != bottom
            select $"{file.Name}:{((IXmlLineInfo)element).LineNumber} {padding}";

        Assert.Empty(uneven);
    }

    private static IEnumerable<(string Name, XDocument Document)> Documents() =>
        RepositoryFiles.Under("src/Granary.App", "*.xaml").Select(file => (RepositoryFiles.Relative(file), XDocument.Load(file, LoadOptions.SetLineInfo)));

    private static bool IsField(XElement element) => Fields.Contains(element.Name.LocalName) || element.Name.LocalName == OwnField;

    private static IEnumerable<XElement> Styles(XDocument document) =>
        document.Descendants().Where(element => element.Name.LocalName == "Style" && Fields.Contains(Target(element)));

    private static string Target(XElement style) => (string?)style.Attribute("TargetType") ?? "";

    private static string? Key(XElement element) => (string?)element.Attributes().FirstOrDefault(attribute => attribute.Name.LocalName == "Key");

    private static bool Centres(XElement style) => Value(style, "controls:FieldText.IsCentered") == "True";

    private static string? Value(XElement style, string property) =>
        (string?)style.Elements().FirstOrDefault(setter => (string?)setter.Attribute("Property") == property)?.Attribute("Value");
}
