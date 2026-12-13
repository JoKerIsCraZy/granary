using System.Xml.Linq;

namespace Granary.Tests.Profiles;

/// <summary>
/// The picker's tile draws the profile's picture as the sidebar and Settings do, through ProfileAvatar and the artwork cache,
/// which draws the server's preset pictures. An older server's are SVG (<c>/profile-avatars/&lt;id&gt;.svg</c>, DiceBear's <c>/svg</c>),
/// and a BitmapImage loaded from the address decodes no SVG: the tile showed the initials instead of the picture the
/// profile has, as the web's picker shows it (pages/Profiles.tsx).
/// </summary>
public sealed class ProfilePickerTemplateTests
{
    private static readonly XNamespace Controls = "using:Granary.App.Controls";

    private static XElement Tile()
    {
        var page = XDocument.Load(Path.Combine(RepositoryFiles.Root, "src", "Granary.App", "Views", "ProfilePickerPage.xaml"));
        return Assert.Single(page.Descendants(), e => e.Name.LocalName == "DataTemplate"
            && (string?)e.Attributes().FirstOrDefault(a => a.Name.LocalName == "DataType") == "vm:ProfileItemViewModel");
    }

    [Fact]
    public void TheTile_DrawsThePictureThroughProfileAvatar_FromTheProfilesAvatar()
    {
        var avatar = Assert.Single(Tile().Descendants(Controls + "ProfileAvatar"));

        Assert.Equal("{x:Bind Avatar}", (string?)avatar.Attribute("Image"));
        Assert.Equal("{x:Bind Initial}", (string?)avatar.Attribute("Initial"));
    }

    [Fact]
    public void TheTile_LoadsNoPictureOfItsOwn()
    {
        Assert.DoesNotContain(Tile().Descendants(), e => e.Name.LocalName == "PersonPicture"
            || e.Attributes().Any(a => a.Value.Contains("AvatarUrl", StringComparison.Ordinal)));
    }
}
