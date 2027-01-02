using System.Xml.Linq;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;

namespace Granary.Tests.Texts;

public sealed class InterfaceLanguageTests
{
    [Fact]
    public void CatalogDiscovery_LeavesOutMissingFilesAndPreservesTheOrder()
    {
        var available = TextCatalog.AvailableLanguages(["he", "en-XA", "pt-PT", "ar-XB", "en"]);

        Assert.Equal(["he", "pt-PT", "en"], available);
    }

    [Fact]
    public void TheDeviceEditor_OffersTheSameLanguagesAndNamesAsTheProfile()
    {
        var choice = Assert.IsType<DeviceSettingDefinition>(DeviceSettingDefinition.Find("ui.app_language"));

        Assert.Equal(AppLanguage.Enabled, choice.Options);
        Assert.All(choice.Options, tag =>
        {
            Assert.Equal(AppLanguage.Endonym(tag), choice.OptionName(tag));
            Assert.True(choice.TryValue(tag, out var value));
            Assert.Equal(tag, value.GetString());
        });
    }

    [Fact]
    public void Hebrew_IsolatesAHostName_ButKeepsWesternDigits()
    {
        var hebrew = TextLanguage.Load("he");

        Assert.True(hebrew.IsRightToLeft);
        Assert.Null(hebrew.MessageDigits);
        Assert.Contains("\u2068media.example.org\u2069", hebrew.Get("granary.addServer.connectingTo", [("address", "media.example.org")]),
            StringComparison.Ordinal);
    }

    [Fact]
    public void DialogsCreatedOutsideThePage_UseTheAppLanguageWhenShown()
    {
        var missing = new List<string>();
        foreach (string file in RepositoryFiles.Under("src/Granary.App", "*.cs"))
        {
            string source = File.ReadAllText(file).ReplaceLineEndings("\n");
            if ((source.Contains("new ContentDialog", StringComparison.Ordinal)
                || source.Contains(" : ContentDialog\n", StringComparison.Ordinal))
                && !source.Contains(".ShowLocalizedAsync()", StringComparison.Ordinal))
            {
                missing.Add(RepositoryFiles.Relative(file));
            }
        }
        Assert.Empty(missing);
    }

    [Theory]
    [InlineData(1, "פרק אחד")]
    [InlineData(2, "שני פרקים")]
    [InlineData(12, "12 פרקים")]
    public void HebrewEpisodeCounts_AgreeAcrossDownloadsAndIsolateTheSeriesTitle(int count, string expected)
    {
        var language = TextLanguage.Load("he");
        string number = language.Number(count);

        Assert.Equal(expected, language.Get("granary.downloads.episodeCount", [("count", count), ("count_text", number)]));
        Assert.Equal(expected, language.Get("granary.downloadOptions.episodes", [("count", count)]));
        string ready = language.Get("granary.downloads.notice.episodesReady",
            [("count", count), ("count_text", number), ("series", "Pilot 3")]);
        Assert.StartsWith(expected + " מהסדרה ”\u2068Pilot 3\u2069”", ready, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("pt-PT", "1234")]
    [InlineData("pt-BR", "1.234")]
    [InlineData("pl", "1234")]
    [InlineData("en", "1,234")]
    public void MessageNumbers_GroupFourDigitsOnlyWhereTheLocaleDoes(string tag, string expected)
    {
        var catalog = TextFixtures.Catalog(tag, null, """{"granary.number":"{n, number}"}""");
        var language = new TextLanguage(catalog, TextFixtures.EnglishCatalog(), logger: null);

        Assert.Equal(expected, language.Get("granary.number", [("n", 1234)]));
    }

    [Theory]
    [MemberData(nameof(WebCatalogFilesTests.Languages), MemberType = typeof(WebCatalogFilesTests))]
    public void EachPickerLanguage_FormatsBothWebAndGranaryMessages(string tag)
    {
        var language = TextLanguage.Load(tag);

        Assert.Equal(tag, language.Tag);
        Assert.NotEmpty(language.Get("common.cancel"));
        string empty = language.Get("granary.watchlist.titlesTabName", [("count", 0), ("attention", "no")]);
        string titles = language.Get("granary.watchlist.titlesTabName", [("count", 5), ("attention", "no")]);
        string attention = language.Get("granary.watchlist.titlesTabName", [("count", 5), ("attention", "yes")]);
        Assert.NotEmpty(empty);
        Assert.NotEmpty(titles);
        Assert.NotEmpty(attention);
        Assert.NotEqual(empty, titles);
        Assert.NotEqual(titles, attention);
    }

    [Theory]
    [InlineData(1, "1 epizode", "1 stunda")]
    [InlineData(2, "2 epizodes", "2 stundas")]
    [InlineData(10, "10 epizožu", "10 stundu")]
    [InlineData(11, "11 epizožu", "11 stundu")]
    [InlineData(21, "21 epizode", "21 stunda")]
    public void LatvianCounts_UseTheGenitivePluralForTensAndTeens(int count, string episodes, string hours)
    {
        var language = TextLanguage.Load("lv");

        Assert.Equal(episodes, language.Get("granary.downloads.episodeCount", [("count", count), ("count_text", language.Number(count))]));
        Assert.Equal(episodes, language.Get("granary.downloadOptions.episodes", [("count", count)]));
        Assert.Equal(hours, language.Get("granary.player.spokenHours", [("hours", count)]));
    }

    [Theory]
    [InlineData("en", "Scroll left", "Scroll right")]
    [InlineData("ar", "التمرير لليمين", "التمرير لليسار")]
    [InlineData("he", "גלילה ימינה", "גלילה שמאלה")]
    public void TheScreenReader_AnnouncesTheDirectionOfEachCarouselArrow(string tag, string previous, string next)
    {
        using var _ = AppText.Use(TextLanguage.Load(tag));

        foreach (string group in new[] { "web.catalog", "web.detail", "web.common.ui" })
        {
            string left = $"{group}.carousel.scrollLeft";
            string right = $"{group}.carousel.scrollRight";
            Assert.Equal(previous, AppText.InReadingOrder(left, right));
            Assert.Equal(next, AppText.InReadingOrder(right, left));
        }
    }

    [Theory]
    [InlineData("Controls/MediaRow.xaml")]
    [InlineData("Controls/EpisodesSection.xaml")]
    [InlineData("Controls/FeaturedBannerControls.xaml")]
    [InlineData("Views/AdminPage.xaml")]
    [InlineData("Views/Admin/AdminProblemsView.xaml")]
    [InlineData("Views/SettingsPage.xaml")]
    public void NavigationArrows_MirrorWithTheirButtons(string file)
    {
        var document = XDocument.Load(Path.Combine(RepositoryFiles.Root, "src", "Granary.App", file));
        var arrows = document.Descendants().Where(node =>
            (string?)node.Attribute("Glyph") is "\uE72B" or "\uE72A" or "\uE76B" or "\uE76C" or "\uE892").ToList();

        Assert.NotEmpty(arrows);
        Assert.All(arrows, arrow => Assert.Equal("True", (string?)arrow.Attribute("MirroredWhenRightToLeft")));
    }

    [Fact]
    public void PageTurnsAndProgress_FollowTheBookEvenWhenTheInterfaceReadsTheOtherWay()
    {
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var page = XDocument.Load(Path.Combine(RepositoryFiles.Root, "src", "Granary.App", "Views", "ReaderPage.xaml"));
        XElement Element(string name) => page.Descendants().Single(node => (string?)node.Attribute(xaml + "Name") == name);

        const string direction = "{x:Bind ReadingDirection(ViewModel.TurnsRightToLeft), Mode=OneWay}";
        Assert.Equal(direction, (string?)Element("Scrub").Attribute("FlowDirection"));
        Assert.Same(Element("Previous").Parent, Element("Next").Parent);
        foreach (string name in new[] { "Previous", "Next" })
        {
            var arrow = Element(name).Descendants().Single(node => node.Name.LocalName == "FontIcon");
            Assert.Equal("True", (string?)arrow.Attribute("MirroredWhenRightToLeft"));
            Assert.Equal(direction, arrow.AncestorsAndSelf().Attributes("FlowDirection").First().Value);
        }
        Assert.DoesNotContain(Element("Leave").AncestorsAndSelf().Attributes("FlowDirection"), a => a.Value == direction);
    }

    [Theory]
    [InlineData("Views/WatchPartyRoomPage.xaml", "ViewModel.InviteText, Mode=OneWay")]
    [InlineData("Views/CollectionEditorPage.xaml", "ViewModel.PosterLink, Mode=TwoWay, UpdateSourceTrigger=PropertyChanged")]
    [InlineData("Views/Admin/AdminActivityView.xaml", "ViewModel.IpQuery, Mode=TwoWay, UpdateSourceTrigger=PropertyChanged")]
    [InlineData("Views/Admin/AdminPasswordResetDialog.xaml", "ViewModel.ResetUrl, Mode=OneWay")]
    [InlineData("Views/ServersPage.xaml", "Url")]
    [InlineData("Views/Settings/DevicesSettingsView.xaml", "IpAddress")]
    [InlineData("Views/Admin/AdminUserDetailView.xaml", "IpAddress")]
    public void RawAddresses_StayLeftToRightWhenDisplayedOrEdited(string file, string binding)
    {
        var document = XDocument.Load(Path.Combine(RepositoryFiles.Root, "src", "Granary.App", file));
        var address = document.Descendants().Single(node => (string?)node.Attribute("Text") == $"{{x:Bind {binding}}}");

        Assert.Equal("LeftToRight", address.AncestorsAndSelf().Attributes("FlowDirection").FirstOrDefault()?.Value);
    }

    [Theory]
    [InlineData("MainWindow.xaml", "Splash")]
    [InlineData("Controls/ConnectPhonePanel.xaml", "QrImage")]
    [InlineData("Controls/DeviceSignInPanel.xaml", "QrImage")]
    [InlineData("Views/Settings/MpvConfigEditorView.xaml", "Editor")]
    [InlineData("Views/PlayerPage.xaml", "VideoHost")]
    [InlineData("Views/PlayerPage.xaml", "SeekBar")]
    [InlineData("Views/PlayerPage.xaml", "VolumeSlider")]
    [InlineData("Views/PlayerPage.xaml", "MoreVolumeSlider")]
    [InlineData("Controls/SpeedTrack.xaml", "Segments")]
    [InlineData("Views/ReaderPage.xaml", "Sheet")]
    [InlineData("Views/PlayerPage.xaml", "DockSeekBar")]
    [InlineData("Views/PlayerPage.xaml", "Transport")]
    [InlineData("Views/AddServerPage.xaml", "AddressBox")]
    public void DirectionalSurfaces_AreNotMirroredWithTheInterface(string file, string name)
    {
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var document = XDocument.Load(Path.Combine(RepositoryFiles.Root, "src", "Granary.App", file));
        var element = document.Descendants().Single(node => (string?)node.Attribute(xaml + "Name") == name);

        var direction = element.AncestorsAndSelf().Attributes("FlowDirection").FirstOrDefault();
        Assert.Equal("LeftToRight", direction?.Value);
    }

    [Fact]
    public void TheMiniPlayer_AndItsClickTargets_FollowTheSameLayoutDirection()
    {
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var page = XDocument.Load(Path.Combine(RepositoryFiles.Root, "src", "Granary.App", "Views", "PlayerPage.xaml"));
        XElement Element(string name) => page.Descendants().Single(node => (string?)node.Attribute(xaml + "Name") == name);

        var picture = Element("VideoFrame");
        foreach (string name in new[] { "DockBar", "DockVideoButton", "DockVideoHover", "MiniPlayerButton" })
        {
            var overlay = Element(name);
            Assert.Same(picture.Parent, overlay.Parent);
            Assert.Equal((string?)picture.Attribute("FlowDirection"), (string?)overlay.Attribute("FlowDirection"));
        }
    }
}
