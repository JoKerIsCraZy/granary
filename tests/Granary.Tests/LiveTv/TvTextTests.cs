using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.ViewModels.LiveTv;

namespace Granary.Tests.LiveTv;

/// <summary>What Live TV writes about channels and programs, as the web's <c>components/tv</c> does.</summary>
public sealed class TvTextTests
{
    private static readonly DateTimeOffset Eight = new(2026, 10, 1, 20, 0, 0, TimeSpan.Zero);
    private static readonly TvZone Utc = TvZone.Find("UTC")!;

    [Fact]
    public void AnEpisode_IsKnownByItsSeries_WithItsOwnLine()
    {
        var slot = new TvSlot(Program("Guide title") with { Subtitle = "Guide episode" },
            new TvProgramSummary("m1", "episode", "Landfall", SeriesTitle: "The Long Voyage", SeasonNumber: 2, EpisodeNumber: 5, Year: 2021));

        Assert.Equal("The Long Voyage (2021)", TvText.Heading(slot));
        Assert.Equal("S2:E5 · Landfall", TvText.EpisodeLine(slot));
    }

    [Fact]
    public void AnUntitledEpisode_IsNamedByItsNumberOnce()
    {
        Assert.Equal("S2:E5", TvText.EpisodeLine(new TvSlot(Program("Show") with { Subtitle = "Episode 5", SeasonNumber = 2, EpisodeNumber = 5 })));
        Assert.Equal("Episode 5", TvText.EpisodeLine(new TvSlot(Program("Show") with { EpisodeNumber = 5 })));
    }

    [Theory]
    [InlineData("The Glass Horizon", 2024, "The Glass Horizon (2024)")]
    [InlineData("The Glass Horizon (2024)", 2024, "The Glass Horizon (2024)")]
    [InlineData("The Glass Horizon", null, "The Glass Horizon")]
    public void AYear_IsWrittenOnce(string title, int? year, string expected) => Assert.Equal(expected, TvText.TitleWithYear(title, year));

    [Fact]
    public void AMovie_HasItsGenresAndRatingUnderIt()
    {
        var slot = new TvSlot(Program("Movie") with { Rating = "PG" }, new TvProgramSummary("m1", "movie", "Movie", ["Drama", "Comedy", "War"], ContentRating: "PG-13"));

        Assert.Equal("Drama · Comedy · PG-13", TvText.SecondLine(slot));
        Assert.Equal("PG", TvText.SecondLine(new TvSlot(Program("Movie") with { Rating = "PG" })));
    }

    [Theory]
    [InlineData(0, 37, "37m")]
    [InlineData(30, 36, "37m")]
    [InlineData(0, 90, "1h 30m")]
    [InlineData(5, 0, "1m")]
    public void TheTimeLeft_IsRoundedUp(int seconds, int minutes, string expected) =>
        Assert.Equal(expected, TvText.TimeLeft(Eight.AddMinutes(minutes).AddSeconds(seconds), Eight));

    [Fact]
    public void TheLastMinute_CountsItsSeconds()
    {
        Assert.Equal("12s", TvText.TimeLeftExact(Eight.AddSeconds(12), Eight));
        Assert.Equal("1m", TvText.TimeLeftExact(Eight.AddSeconds(60), Eight));
    }

    [Fact]
    public void AClipOfSeconds_IsNotSaidToLastAMinute()
    {
        string range = TvText.TimeRange(Eight.AddSeconds(43), Eight.AddSeconds(63), Utc);

        Assert.Contains(Utc.Time(Eight.AddSeconds(43), seconds: true), range);
        Assert.DoesNotContain(Utc.Time(Eight.AddHours(1), seconds: true), TvText.TimeRange(Eight, Eight.AddHours(1), Utc));
    }

    [Fact]
    public void ALaterProgram_NamesTomorrow_AndItsDayOnAnyOther()
    {
        Assert.Equal(Utc.Time(Eight.AddHours(1)), TvText.UpcomingTime(Eight.AddHours(1), Eight, Utc));
        Assert.Equal("Tomorrow " + Utc.Time(Eight.AddHours(5)), TvText.UpcomingTime(Eight.AddHours(5), Eight, Utc));
        Assert.StartsWith(Utc.Day(Eight.AddDays(3), isShort: true), TvText.UpcomingTime(Eight.AddDays(3), Eight, Utc));
    }

    [Fact]
    public void AnOverviewTheServerCut_EndsAtAWord()
    {
        string whole = string.Join(' ', Enumerable.Repeat("harbour", 34)) + " half";

        Assert.Equal(string.Join(' ', Enumerable.Repeat("harbour", 34)) + "…", TvText.Overview(whole));
        Assert.Equal("Short, and whole", TvText.Overview(" Short, and whole "));
        Assert.Equal(whole + ".", TvText.Overview(whole + "."));
    }

    [Theory]
    [InlineData("Daily News", "DN")]
    [InlineData("Movies", "MO")]
    [InlineData("ZZ | Daily News | HD", "DN")]
    [InlineData("(ABC 12) | Nature Hour", "NH")]
    [InlineData("ZZ: Harbour Channel", "HC")]
    [InlineData("24", "24")]
    [InlineData("\U00020BB7\u91CE", "\U00020BB7\u91CE")]
    [InlineData("★", "?")]
    public void AChannelWithoutALogo_ShowsTheLettersThatTellItApart(string name, string expected) => Assert.Equal(expected, TvMonogram.Of(name));

    [Fact]
    public void ThePicturesTheServerFetches_AreAskedForAtTheWidthTheyAreDrawnAt()
    {
        var server = new Uri("https://nas.example/silo");

        Assert.Equal("https://nas.example/silo/api/v2/tv/channel-logos/ch-1/abc?w=128", TvPictures.Logo(server, "/api/v2/tv/channel-logos/ch-1/abc")!.AbsoluteUri);
        Assert.Equal("https://nas.example/silo/api/v2/tv/program-images/p1?v=2&w=640", TvPictures.Program(server, "/api/v2/tv/program-images/p1?v=2", 400)!.AbsoluteUri);
        // An administrator's own logo has one size.
        Assert.Equal("https://nas.example/silo/api/v2/artwork/x/w300.webp?exp=1", TvPictures.Logo(server, "/api/v2/artwork/x/w300.webp?exp=1")!.AbsoluteUri);
    }

    [Fact]
    public void OnlyAPictureTheServerFetches_IsAskedForAgain()
    {
        var logo = new Uri("https://nas.example/api/v2/tv/channel-logos/ch-1/abc?w=128");

        Assert.True(TvPictures.MayComeLater(logo));
        Assert.False(TvPictures.MayComeLater(new Uri("https://nas.example/api/v2/artwork/x/w300.webp")));
        Assert.Equal([3.0, 6.0, 12.0], Enumerable.Range(0, TvPictures.Retries).Select(tried => TvPictures.RetryDelay(tried).TotalSeconds));
        Assert.EndsWith("?w=128&retry=2", TvPictures.Again(logo, 2).AbsoluteUri);
    }

    [Fact]
    public void Groups_AreFoundByEveryWord_AndToldApartByCase()
    {
        string[] names = ["Local News", "News  Talk", "Sports"];

        Assert.Equal(["Local News", "News  Talk"], TvGroups.Matching(names, "news", name => name));
        Assert.Equal(["News  Talk"], TvGroups.Matching(names, " talk NEWS ", name => name));
        Assert.True(TvGroups.IsSame("News  Talk", "News Talk "));
        Assert.False(TvGroups.IsSame("News", "news"));
    }

    [Fact]
    public void ACard_SaysWhatIsOn_HowFarItIs_AndWhatFollows()
    {
        var page = TvPayloads.Page(TvPayloads.OnNow);

        var text = OnNowText.Of(page.Items[0], page.ServerTime, Utc);

        Assert.Equal("The Glass Horizon (2024)", text.Heading);
        Assert.Equal("Science Fiction · Thriller · PG-13", text.SecondLine);
        Assert.Equal("1h 18m left", text.TimeLeft);
        Assert.Equal(30, text.Percent);
        Assert.Equal("The Long Voyage (2021)", text.NextHeading);
        Assert.True(text.ShowsNext);
        Assert.True(text.ShowsProgress);
    }

    [Fact]
    public void AChannelWithNothingOn_SaysSo_AndOneWithoutAGuideSaysThat()
    {
        var nothing = OnNowText.Of(TvPayloads.Page(TvPayloads.OnNow).Items[1], Eight, Utc);
        var unlisted = OnNowText.Of(new TvOnNowItem(Channel(), new TvSlot(Program("Unlisted") with { Listing = "none" })), Eight, Utc);

        Assert.Equal("Nothing is on right now", nothing.Heading);
        Assert.True(nothing is { IsOffAir: true, ShowsNothingNext: true });
        Assert.Equal("No listings", unlisted.Heading);
        // Nobody knows what follows: "nothing" would be a claim.
        Assert.True(unlisted is { IsOffAir: false, HasProgram: false, ShowsNothingNext: false });
    }

    [Fact]
    public void AProgramThatRanOut_StopsCounting()
    {
        var item = new TvOnNowItem(Channel(), new TvSlot(Program("Late") with { IsLive = true }));

        Assert.Equal(TvProgramMark.Live, OnNowText.Of(item, Eight, Utc).Mark);
        Assert.True(OnNowText.Of(item, Eight.AddHours(2), Utc) is { IsEnded: true, TimeLeft: "", ShowsProgress: false, Mark: TvProgramMark.None });
    }

    [Fact]
    public void AChannelFoundByALaterProgram_NamesIt()
    {
        var match = new TvSearchMatch("upcoming", "p9", "Cup Final", Eight.AddHours(2), Eight.AddHours(4));
        var text = OnNowText.Of(new TvOnNowItem(Channel() with { Matched = match }, new TvSlot(Program("Other"))), Eight, Utc);

        Assert.Contains("Cup Final", text.Match);
        Assert.False(text.ShowsNext || text.ShowsNothingNext);
        // Once it has begun, the card says it by itself.
        Assert.Equal("", OnNowText.Of(new TvOnNowItem(Channel() with { Matched = match }), Eight.AddHours(3), Utc).Match);
    }

    [Fact]
    public void TheNextPrograms_NameTheZone_WhenTheClocksGoBackBetweenThem()
    {
        var zone = TvZone.Find("America/New_York")!;
        var first = new DateTimeOffset(2026, 11, 1, 5, 30, 0, TimeSpan.Zero);
        TvSlot[] slots = [Slot("a", first), Slot("b", first.AddHours(1))];

        var next = ProgramDetailsText.UpNextOf([.. slots.Select(Next)], zone);

        Assert.Equal([$"{zone.Time(first)} {zone.Abbreviation(first)}", $"{zone.Time(first)} {zone.Abbreviation(first.AddHours(1))}"], next.Select(entry => entry.Time));
        Assert.NotEqual(next[0].Time, next[1].Time);

        static TvSlot Slot(string title, DateTimeOffset at) => new(Program(title) with { StartAt = at, EndAt = at.AddMinutes(30) });
    }

    [Fact]
    public void TheNextPrograms_AreTimedToTheSecond_WhenTwoStartInOneMinute()
    {
        TvSlot[] clips = [Slot("a", 0), Slot("b", 20), Slot("c", 90)];

        var next = ProgramDetailsText.UpNextOf([.. clips.Select(Next)], Utc);

        Assert.Equal(["a", "b", "c"], next.Select(entry => entry.Heading));
        Assert.Equal(Utc.Time(Eight.AddSeconds(20), seconds: true), next[1].Time);
        Assert.Equal(Utc.Time(Eight), ProgramDetailsText.UpNextOf([Next(clips[0])], Utc)[0].Time);

        static TvSlot Slot(string title, int seconds) =>
            new(Program(title) with { StartAt = Eight.AddSeconds(seconds), EndAt = Eight.AddSeconds(seconds + 10) });
    }

    [Fact]
    public void TheFacts_NameEachThingOnce()
    {
        var program = Program("Cup Final") with
        {
            Kind = "sports", Categories = ["Sports", " Football ", "Football", ""], IsLive = true, IsNew = true, StarRating = "3/4",
        };

        var facts = ProgramDetailsText.FactsOf(new TvSlot(program), isOn: true);

        Assert.Equal(["Sports", "1h 0m", "LIVE", "Football", "NEW", "3/4"], facts.Select(fact => fact.Text));
        Assert.NotNull(facts[0].Color);
        Assert.Equal("Live", facts[2].Label);
        Assert.DoesNotContain(ProgramDetailsText.FactsOf(new TvSlot(program), isOn: false), fact => fact.Style == TvFactStyle.Live);
    }

    [Fact]
    public void TheCredits_StandByRole_AndLeaveOutARoleNobodyKnows()
    {
        var credits = ProgramDetailsText.CreditsOf([new("director", "A. Mora"), new("actor", "B. Lind"), new("grip", "C. Ode"), new("actor", "D. Pai")]);

        Assert.Equal(["Director", "Cast"], credits.Select(line => line.Role));
        Assert.Equal("B. Lind and D. Pai", credits[1].Names);
    }

    private static TvPanelNext Next(TvSlot slot) => new(slot.Program.StartAt, slot);

    private static TvChannel Channel() => new("ch-1", "Channel", "live", Favorite: false, Number: "12");

    private static TvProgram Program(string title) => new("p1", "ch-1", Eight.AddMinutes(-30), Eight.AddMinutes(30), title);
}
