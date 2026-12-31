using System.Net;
using Granary.Core.Abstractions;
using Granary.Core.Api.WatchParty;
using Granary.Core.Auth;
using Granary.Core.LiveTv.Watch;
using Granary.Core.Playback;
using Granary.Core.WatchParty;
using Granary.Tests.Browse;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;
using Granary.Tests.WatchParty;

namespace Granary.Tests.LiveTv.Watch;

/// <summary>The way into a channel, which asks a viewer in a Watch Party first (the web's <c>TVWatch.tsx</c>).</summary>
public sealed class ChannelOpenerTests : IAsyncDisposable
{
    private readonly RecordingNavigation _navigation = new();
    private readonly FakeConfirmation _confirmation = new();
    private readonly LogSink _logs = new();
    private WatchPartySession? _party;

    public async ValueTask DisposeAsync()
    {
        if (_party is { } party)
        {
            await party.LeaveAsync();
        }
    }

    [Fact]
    public async Task AChannel_OpensInThePlayer()
    {
        Assert.True(await new ChannelOpener(_navigation).OpenAsync("c1"));

        Assert.Equal("c1", Opened());
        Assert.Empty(_confirmation.Asked);
    }

    [Fact]
    public async Task InAWatchParty_TheViewerIsAskedToLeaveIt()
    {
        var party = await JoinedAsync(WatchPartyPayloads.Room());

        Assert.True(await new ChannelOpener(_navigation, party, _confirmation).OpenAsync("c1"));

        Assert.Equal(("Leave Watch Party", "Room code · ABCD1234", "Leave and play"), Assert.Single(_confirmation.Asked));
        Assert.False(party.IsInRoom);
        Assert.Equal("c1", Opened());
    }

    [Fact]
    public async Task WhoStaysInTheParty_WatchesNoChannel()
    {
        var party = await JoinedAsync(WatchPartyPayloads.Room());
        _confirmation.Answer = false;

        Assert.False(await new ChannelOpener(_navigation, party, _confirmation).OpenAsync("c1"));

        Assert.True(party.IsInRoom);
        Assert.Empty(_navigation.Navigations);
    }

    [Fact]
    public async Task WhileTheQuestionStands_AnotherChannelAsksNoSecondOne()
    {
        var party = await JoinedAsync(WatchPartyPayloads.Room());
        var opener = new ChannelOpener(_navigation, party, _confirmation);
        _confirmation.WhileAsking = async () => Assert.False(await opener.OpenAsync("c2"));

        await opener.OpenAsync("c1");

        Assert.Single(_confirmation.Asked);
        Assert.Equal("c1", Opened());
    }

    private string? Opened()
    {
        var (route, parameter) = Assert.Single(_navigation.Navigations);
        Assert.Equal(AppRoute.Player, route);
        var request = Assert.IsType<PlayRequest>(parameter);
        Assert.True(request.IsChannel);
        return request.ChannelId;
    }

    private async Task<WatchPartySession> JoinedAsync(string room)
    {
        var silo = new ScriptedSilo();
        silo.On(HttpMethod.Post, "api/v2/watch-together/join", ScriptedSilo.Json(HttpStatusCode.OK, WatchPartyPayloads.Answer(room)));
        silo.On(HttpMethod.Post, "api/v2/watch-together/rooms/" + WatchPartyPayloads.RoomId + "/ws-ticket",
            ScriptedSilo.Json(HttpStatusCode.OK, WatchPartyPayloads.TicketAnswer));
        var api = new WatchPartyApi(silo.Http);
        var session = new FakeSessionManager { State = SessionState.Ready, ActiveServer = ScriptedSilo.Server, ProfileId = "7" };
        var clock = new ManualTimeProvider();
        _party = new WatchPartySession(session, api, () => new WatchPartyConnection(api, () => new FakeRealtimeSocket { Picks = WatchPartyApi.Protocol },
            clock, _logs.For<WatchPartyConnection>()), new ImmediateDispatcher(), _logs.For<WatchPartySession>(), time: clock);
        await _party.JoinAsync("ABCD1234", TestContext.Current.CancellationToken);
        return _party;
    }
}
