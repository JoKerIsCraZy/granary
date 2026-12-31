using Granary.Core.Overlays;

namespace Granary.Tests.Overlays;

/// <summary>Which badges a card shows and how they look, as the web's CardOverlays resolves them.</summary>
public sealed class CardBadgesTests
{
    private static readonly OverlayData Movie = new()
    {
        Resolution = "2160p",
        Hdr = "DV",
        Audio = "TrueHD Atmos",
        RatingImdb = 7.85,
        ContentRating = "PG-13",
        Year = 2024,
        Runtime = 135,
        ReleaseType = "REMUX",
    };

    private static CardOverlayPrefs Prefs(OverlayPresetId preset = OverlayPresetId.Classic, params (string Id, OverlayItemConfig Item)[] items) =>
        items.Aggregate(CardOverlayPrefs.Default with { Preset = preset }, (prefs, item) => prefs.With(item.Id, item.Item));

    [Fact]
    public void TheDefaults_ShowResolutionHdrAudio_TopLeft_AndTheReleaseType_BottomLeft()
    {
        var badges = CardBadges.Resolve(Movie, CardOverlayPrefs.Default);

        Assert.Equal(
            [("resolution", "4K", OverlayPosition.TopLeft), ("hdr", "DV", OverlayPosition.TopLeft), ("audio", "TRUEHD ATMOS", OverlayPosition.TopLeft),
             ("release_type", "REMUX", OverlayPosition.BottomLeft)],
            badges.Select(b => (b.Id, b.Text, b.Position)));
    }

    [Fact]
    public void TheCombinedBadge_StandsInForResolutionAndHdr()
    {
        var prefs = Prefs(items: ("resolution_hdr", new OverlayItemConfig(true, OverlayPosition.TopLeft)));

        var badges = CardBadges.Resolve(Movie, prefs);

        Assert.Contains(badges, b => b is { Id: "resolution_hdr", Text: "4K DV" });
        Assert.DoesNotContain(badges, b => b.Id is "resolution" or "hdr");
        Assert.Equal("resolution_hdr", prefs.SuppressedBy("hdr"));
        Assert.Null(prefs.SuppressedBy("audio"));
    }

    [Fact]
    public void TheWidestCombinedBadge_StandsInForTheOthers_AndKnowsItsLines()
    {
        var on = new OverlayItemConfig(true, OverlayPosition.TopLeft);
        var prefs = Prefs(items: [("resolution_hdr", on), ("resolution_hdr_audio", on)]);

        var badge = Assert.Single(CardBadges.Resolve(Movie, prefs), b => b.Position == OverlayPosition.TopLeft);

        Assert.Equal(("resolution_hdr_audio", "4K DV TRUEHD ATMOS"), (badge.Id, badge.Text));
        Assert.Equal(["4K DV", "TRUEHD ATMOS"], badge.Lines);
        Assert.Equal("resolution_hdr_audio", prefs.SuppressedBy("resolution_hdr"));
        // What the file does not have is left out, also the resolution.
        Assert.Contains(CardBadges.Resolve(new OverlayData { Audio = "Atmos" }, prefs), b => b.Text == "ATMOS");
        Assert.Equal(["4K", "DV"], CardBadges.Resolve(Movie with { Audio = null }, prefs)[0].Lines);
    }

    [Fact]
    public void ALineOfACombinedBadge_IsABadge_AndOnlyTheFirstHasTheIcon()
    {
        var prefs = Prefs(OverlayPresetId.Pill, ("resolution_hdr", new OverlayItemConfig(true, OverlayPosition.TopLeft)));

        var badge = CardBadges.Resolve(Movie, prefs)[0];

        Assert.Equal(("4K", "dolby-vision"), (badge.Line(0).Text, badge.Line(0).IconId));
        Assert.Equal(("DV", null), (badge.Line(1).Text, badge.Line(1).IconId));
        Assert.Empty(badge.Line(0).Lines);
    }

    [Theory]
    [InlineData(3, 3, "COMPLETE", "check", "#21c452")]
    [InlineData(2, 3, "2/3", null, "#f59e0b")]
    [InlineData(0, 0, null, null, null)]
    public void Availability_SaysWhatTheLibraryHas(int have, int total, string? text, string? icon, string? accent)
    {
        var prefs = Prefs(OverlayPresetId.Pill, ("availability", new OverlayItemConfig(true, OverlayPosition.TopLeft)));

        var badge = CardBadges.Resolve(new OverlayData { AvailabilityHave = have, AvailabilityTotal = total }, prefs).SingleOrDefault();

        Assert.Equal((text, icon, accent), (badge?.Text, badge?.IconId, badge?.Accent));
    }

    [Fact]
    public void ASide_HoldsFour_AndRatingsStartOnTheLeftOne()
    {
        var on = new OverlayItemConfig(true, OverlayPosition.LeftEdge);
        var prefs = Prefs(items: [("rating_imdb", on), ("year", on), ("runtime", on), ("content_rating", on), ("audio", on)]);

        var side = CardBadges.Resolve(Movie, prefs).Where(b => b.Position == OverlayPosition.LeftEdge).ToList();

        Assert.Equal(CardBadges.MaxPerRail, side.Count);
        Assert.Equal(OverlayPosition.LeftEdge, CardOverlayPrefs.Default.ItemOf("rating_tmdb").Position);
        Assert.Equal(OverlayPosition.RightEdge, CardOverlayPrefs.Default.ItemOf("show_status").Position);
    }

    [Fact]
    public void ACorner_StacksAtMostThree_InTheProfilesOrder()
    {
        var prefs = Prefs(items:
        [
            ("rating_imdb", new OverlayItemConfig(true, OverlayPosition.TopLeft)),
            ("year", new OverlayItemConfig(true, OverlayPosition.TopLeft)),
        ]) with { Order = ["year", "rating_imdb", "resolution"] };

        var corner = CardBadges.Resolve(Movie, prefs).Where(b => b.Position == OverlayPosition.TopLeft).Select(b => b.Id);

        Assert.Equal(["year", "rating_imdb", "resolution"], corner);
        Assert.Equal(CardBadges.MaxPerCorner, corner.Count());
    }

    [Fact]
    public void ABadgeWithoutData_IsLeftOut()
    {
        var badges = CardBadges.Resolve(new OverlayData { Resolution = "1080p" }, CardOverlayPrefs.Default);

        Assert.Equal("1080P", Assert.Single(badges).Text);
    }

    [Fact]
    public void AnIconSpellingTheWord_DropsTheLabel()
    {
        var prefs = Prefs(OverlayPresetId.Pill);

        var audio = Assert.Single(CardBadges.Resolve(new OverlayData { Audio = "Atmos" }, prefs));

        Assert.Equal(("atmos", ""), (audio.IconId, audio.Text));
        Assert.Equal("ATMOS", CardBadges.WordmarkOf("atmos"));
        Assert.Null(CardBadges.WordmarkOf("monitor"));
    }

    [Fact]
    public void Icons_FollowTheStyle_UnlessTheBadgeSaysOtherwise()
    {
        var data = new OverlayData { Resolution = "1080p" };
        var noIcon = Prefs(OverlayPresetId.Pill, ("resolution", new OverlayItemConfig(true, OverlayPosition.TopLeft, ShowIcon: false)));

        Assert.Null(Assert.Single(CardBadges.Resolve(data, CardOverlayPrefs.Default)).IconId);
        Assert.Equal("monitor", Assert.Single(CardBadges.Resolve(data, Prefs(OverlayPresetId.Pill))).IconId);
        Assert.Null(Assert.Single(CardBadges.Resolve(data, noIcon)).IconId);
    }

    [Fact]
    public void TheViewersColour_GoesBeforeTheBadgesOwn()
    {
        var data = new OverlayData { RatingImdb = 6.1 };
        var on = new OverlayItemConfig(true, OverlayPosition.BottomLeft);

        Assert.Equal("#f5c518", Assert.Single(CardBadges.Resolve(data, Prefs(items: ("rating_imdb", on)))).Accent);
        Assert.Equal("#3b82f6", Assert.Single(CardBadges.Resolve(data, Prefs(items: ("rating_imdb", on with { AccentColor = "#3b82f6" })))).Accent);
    }

    [Fact]
    public void APill_InIMDbGold_IsTheWebsColourMix()
    {
        var colors = OverlayPreset.Of(OverlayPresetId.Pill).Colors("#f5c518");

        Assert.Equal(new BadgeColors(new BadgeColor(0xC2, 0x4F, 0x42, 0x1C), BadgeColor.White, BadgeColor.Rgba(255, 255, 255, 0.15)), colors);
    }

    [Fact]
    public void Square_MarksAColouredBadgeOnTheLeftOnly()
    {
        var colors = OverlayPreset.Of(OverlayPresetId.Square).Colors("#10b981");

        Assert.Equal(BadgeColor.FromHex("#10b981"), colors.Text);
        Assert.Equal(BadgeColor.FromHex("#10b981"), colors.LeftBorder);
        Assert.Null(OverlayPreset.Of(OverlayPresetId.Square).Colors(null).LeftBorder);
    }

    [Theory]
    [InlineData("#f5c518", true)]
    [InlineData("#dc2626", false)]
    public void Vibrant_WritesInWhatReadsBetterOnItsColour(string accent, bool black)
    {
        Assert.Equal(black ? BadgeColor.Black : BadgeColor.White, OverlayPreset.Of(OverlayPresetId.Vibrant).Colors(accent).Text);
    }

    [Fact]
    public void Plate_LeadsARatingWithItsSourceAsAChip_AndEdgesItInItsColour()
    {
        var prefs = Prefs(OverlayPresetId.Plate, ("rating_imdb", new OverlayItemConfig(true, OverlayPosition.LeftEdge)));

        var badge = Assert.Single(CardBadges.Resolve(new OverlayData { RatingImdb = 7.85 }, prefs));

        Assert.Equal(("IMDB", "7.9"), (badge.Chip, badge.Text));
        Assert.True(badge.IsScoreOnly);
        Assert.Equal(BadgeColor.FromHex("#f5c518")!.Value with { A = 115 }, OverlayPreset.Of(OverlayPresetId.Plate).Colors("#f5c518").Border);
        // The other styles say it in words.
        Assert.Equal("IMDB 7.9", CardBadges.Resolve(new OverlayData { RatingImdb = 7.85 }, prefs with { Preset = OverlayPresetId.Classic })[0].Text);
    }

    private const string Logo = "00000000000000000000000000000000000000000000000000000000000000aa.webp";
    private const string Whole = "00000000000000000000000000000000000000000000000000000000000000bb.webp";

    private static Dictionary<string, OverlayImage> Library(params string[] refs) =>
        refs.ToDictionary(r => r, r => new OverlayImage(r, "", new Uri("https://silo.test/api/v2/overlay-images/" + r), 60, 30));

    [Fact]
    public void AnUploadedImage_TakesTheIconsPlace_AndARatingsSources()
    {
        var prefs = Prefs(OverlayPresetId.Plate, ("rating_imdb", new OverlayItemConfig(true, OverlayPosition.LeftEdge) { Image = Logo }),
            ("resolution", new OverlayItemConfig(true, OverlayPosition.TopLeft) { Image = Logo })) with { Images = Library(Logo) };
        var data = new OverlayData { RatingImdb = 7, Resolution = "1080p" };

        var badges = CardBadges.Resolve(data, prefs);

        Assert.Equal((Logo, null, "1080P"), (badges[0].Image?.Ref, badges[0].IconId, badges[0].Text));
        Assert.Equal((Logo, null, "7.0"), (badges[1].Image?.Ref, badges[1].Chip, badges[1].Text));
        // One that did not load, or is no longer listed, leaves the badge as it is without it.
        Assert.Equal("monitor", CardBadges.Resolve(data, prefs, new HashSet<string> { Logo })[0].IconId);
        Assert.Equal("IMDB", CardBadges.Resolve(data, prefs with { Images = Library() })[1].Chip);
    }

    [Fact]
    public void AnImageForAValue_IsTheWholeBadge_WhileItHasThatValue()
    {
        var item = new OverlayItemConfig(true, OverlayPosition.TopLeft) { ValueImages = new Dictionary<string, string> { ["2160p DV"] = Whole } };
        var prefs = Prefs(items: ("resolution_hdr", item)) with { Images = Library(Whole) };

        Assert.Equal(Whole, CardBadges.Resolve(Movie, prefs)[0].ValueImage?.Ref);
        Assert.Null(CardBadges.Resolve(Movie with { Hdr = null }, prefs)[0].ValueImage);
    }

    [Fact]
    public void Letters_StayAsWritten_WhereTheProfileSaysSo()
    {
        var prefs = Prefs() with { Style = new OverlayStyle(Uppercase: false) };

        Assert.Contains("TrueHD Atmos", CardBadges.Resolve(Movie, prefs).Select(b => b.Text));
    }

    [Theory]
    [InlineData("blue")]
    [InlineData("#12345")]
    [InlineData("#gggggg")]
    [InlineData(null)]
    public void AColourThatIsNotHex_IsNone(string? hex) => Assert.Null(BadgeColor.FromHex(hex));
}
