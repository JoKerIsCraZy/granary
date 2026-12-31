using System.Xml;
using System.Xml.Linq;

namespace Granary.Tests.Admin;

/// <summary>
/// The admin pages' tables of five columns and more scroll sideways in a narrow window. Without a scroller of their own
/// their columns are squeezed until headings and values are cut or run into each other, as the page itself does not scroll
/// sideways.
/// </summary>
public sealed class AdminTableTests
{
    private const int WideTable = 5;

    [Fact]
    public void AWideAdminTable_ScrollsSideways()
    {
        var squeezed = Tables()
            .Where(table => !table.Rows.Ancestors().Any(IsSidewaysScroller))
            .Select(table => table.Place)
            .ToList();

        Assert.Empty(squeezed);
    }

    [Fact]
    public void AWideAdminTable_HasTheSameColumnsInItsHeadingAndItsRows()
    {
        var apart = Tables()
            .Where(table => table.Rows.ElementsBeforeSelf().LastOrDefault(element => Columns(element).Count > 0) is { } heading
                && !Columns(heading).SequenceEqual(table.Columns))
            .Select(table => table.Place)
            .ToList();

        Assert.Empty(apart);
    }

    [Fact]
    public void ATableWithoutAScroller_IsFound()
    {
        var page = XDocument.Parse("""
            <StackPanel xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
              <ItemsControl>
                <ItemsControl.ItemTemplate>
                  <DataTemplate>
                    <Grid>
                      <Grid.ColumnDefinitions>
                        <ColumnDefinition Width="*" />
                        <ColumnDefinition Width="*" />
                        <ColumnDefinition Width="*" />
                        <ColumnDefinition Width="*" />
                        <ColumnDefinition Width="64" />
                      </Grid.ColumnDefinitions>
                    </Grid>
                  </DataTemplate>
                </ItemsControl.ItemTemplate>
              </ItemsControl>
            </StackPanel>
            """, LoadOptions.SetLineInfo);

        var table = Assert.Single(TablesOf(page, "page"));
        Assert.Equal(["*", "*", "*", "*", "64"], table.Columns);
        Assert.DoesNotContain(table.Rows.Ancestors(), IsSidewaysScroller);
    }

    private static IEnumerable<Table> Tables()
    {
        var tables = RepositoryFiles.Under("src/Granary.App/Views/Admin", "*.xaml")
            .SelectMany(file => TablesOf(XDocument.Load(file, LoadOptions.SetLineInfo), RepositoryFiles.Relative(file)))
            .ToList();
        Assert.NotEmpty(tables);
        return tables;
    }

    // Each list whose rows are a grid of columns, or a button around one.
    private static IEnumerable<Table> TablesOf(XDocument document, string file) =>
        from rows in document.Descendants()
        where rows.Name.LocalName == "ItemsControl"
        let template = rows.Elements().FirstOrDefault(element => element.Name.LocalName == "ItemsControl.ItemTemplate")
        where template is not null
        let columns = template.Descendants().Take(3).Select(Columns).FirstOrDefault(found => found.Count > 0) ?? []
        where columns.Count >= WideTable
        select new Table($"{file}:{((IXmlLineInfo)rows).LineNumber}", rows, columns);

    private static List<string> Columns(XElement grid) =>
        [.. grid.Elements().Where(element => element.Name.LocalName == "Grid.ColumnDefinitions").Elements()
            .Select(column => column.Attribute("Width")?.Value ?? "*")];

    // Either Granary's own (SidewaysTable) or a ScrollViewer around the table alone; the page's scroller is another file's.
    private static bool IsSidewaysScroller(XElement element) =>
        (element.Name.LocalName == "ScrollView" && element.Attributes().Any(a => a.Name.LocalName == "SidewaysTable.LeastWidth"))
        || element.Name.LocalName == "ScrollViewer";

    private sealed record Table(string Place, XElement Rows, List<string> Columns);
}
