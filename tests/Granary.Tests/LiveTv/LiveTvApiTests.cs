using System.Net;
using Granary.Core.Api;
using Granary.Core.Api.Images;
using Granary.Core.Api.LiveTv;
using Granary.Tests.Profiles;

namespace Granary.Tests.LiveTv;

public sealed class LiveTvApiTests
{
    private readonly ScriptedSilo _silo = new();

    private LiveTvApi Api => new(_silo.Http);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task WhatIsOnNow_IsReadWithItsProgramsAndTheLibrarysTitles()
    {
        _silo.On(HttpMethod.Get, "api/v2/tv/on-now", ScriptedSilo.Json(HttpStatusCode.OK, TvPayloads.OnNow));

        var page = await Api.ListOnNowAsync(ScriptedSilo.Base, TvFilter.All, 0, 50, ImageParameters.None, Token);

        Assert.Equal(["ch-000", "ch-002"], page.Items.Select(item => item.Channel.Id));
        var movies = page.Items[0];
        Assert.True(movies.Channel.Favorite);
        Assert.Equal("The Glass Horizon", movies.Now!.Program.Title);
        Assert.Equal(new DateTimeOffset(2026, 1, 2, 19, 22, 0, TimeSpan.Zero), movies.Now.Program.EndAt);
        Assert.Equal(112, movies.Now.Summary!.Runtime);
        Assert.Equal("The Long Voyage", movies.Next!.Summary!.SeriesTitle);
        Assert.Null(page.Items[1].Now);
        Assert.Equal("no_program", page.Items[1].Reason);
        Assert.Equal(2, page.Position!.Total);
        Assert.Equal(TvPayloads.Revision, page.LineupRevision);
        Assert.Equal(new DateTimeOffset(2026, 1, 2, 18, 4, 5, TimeSpan.Zero), page.ServerTime);
        Assert.All(_silo.Sent, sent => Assert.Equal(SiloAuth.Profile, sent.Auth));
    }

    [Fact]
    public async Task AFilter_IsSentAsTheServerNamesItsParts()
    {
        _silo.On(HttpMethod.Get, "api/v2/tv/on-now", ScriptedSilo.Json(HttpStatusCode.OK, TvPayloads.OnNow));

        await Api.ListOnNowAsync(ScriptedSilo.Base, new TvFilter(FavoritesOnly: true, Group: "News & Talk", Kind: "sports", Search: "  cup "), 100, 50,
            ImageParameters.None, Token);
        await Api.ListOnNowAsync(ScriptedSilo.Base, new TvFilter(Uncollected: true), 0, 8, ImageParameters.None, Token);
        await Api.ListOnNowAsync(ScriptedSilo.Base, new TvFilter("col-1"), 0, 8, ImageParameters.None, Token);

        Assert.Equal(
            ["?favorites_only=true&group=News%20%26%20Talk&program_kind=sports&q=cup&offset=100&limit=50", "?uncollected=true&limit=8", "?collection_id=col-1&limit=8"],
            _silo.Sent.Select(sent => sent.Uri.Query));
    }

    [Fact]
    public async Task AList_OpensAtAChannelANumberOrAPlace()
    {
        _silo.On(HttpMethod.Get, "api/v2/tv/on-now", ScriptedSilo.Json(HttpStatusCode.OK, TvPayloads.OnNow));

        foreach (var place in new[] { new TvListPlace(Around: "ch-000"), new TvListPlace(FromNumber: "5.1"), new TvListPlace(Offset: 80), default })
        {
            await Api.OpenOnNowAsync(ScriptedSilo.Base, new TvFilter(FavoritesOnly: true), place, 80, ImageParameters.None, Token);
        }
        await Api.OpenOnNowAsync(ScriptedSilo.Base, new TvFilter(Uncollected: true), new TvListPlace(Around: "ch-000"), 80, ImageParameters.None, Token);

        Assert.Equal(
            ["?favorites_only=true&around=ch-000&limit=80", "?favorites_only=true&from_number=5.1&limit=80", "?favorites_only=true&offset=80&limit=80",
                "?favorites_only=true&limit=80", "?uncollected=true&around=ch-000&limit=80"],
            _silo.Sent.Select(sent => sent.Uri.Query));
    }

    [Fact]
    public async Task ASearch_IsCutToWhatTheServerTakes()
    {
        _silo.On(HttpMethod.Get, "api/v2/tv/channels", ScriptedSilo.Json(HttpStatusCode.OK, TvPayloads.Count(0)));

        await Api.ListChannelsAsync(ScriptedSilo.Base, new TvFilter(Search: new string('a', 300)), 1, Token);

        Assert.Equal($"?q={new string('a', 200)}&limit=1", Assert.Single(_silo.Sent).Uri.Query);
    }

    [Theory]
    [InlineData(true, "PUT")]
    [InlineData(false, "DELETE")]
    public async Task AMark_IsPutAndTakenOffForTheProfileThatMadeIt(bool isSet, string method)
    {
        _silo.On(new HttpMethod(method), "api/v2/tv/favorites/ch%2F1", ScriptedSilo.NoContent())
            .On(new HttpMethod(method), "api/v2/tv/hidden-collections/col-1", ScriptedSilo.NoContent());

        await Api.SetFavoriteAsync(ScriptedSilo.Base, "ch/1", isSet, "7", Token);
        await Api.SetCollectionHiddenAsync(ScriptedSilo.Base, "col-1", isSet, "7", Token);

        Assert.Equal(2, _silo.Sent.Count);
    }

    [Fact]
    public async Task AProfileThatNoLongerActs_MarksNothing()
    {
        _silo.On(HttpMethod.Put, "api/v2/tv/favorites/ch-1", ScriptedSilo.NoContent());
        _silo.ActingProfile = () => "8";

        await Assert.ThrowsAsync<ProfileChangedException>(() => Api.SetFavoriteAsync(ScriptedSilo.Base, "ch-1", true, "7", Token));

        Assert.Empty(_silo.Sent);
    }
}
