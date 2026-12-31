using System.Net;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Watch;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;
using Granary.Tests.Settings;

namespace Granary.Tests.LiveTv.Watch;

/// <summary>Where the channel keys go, from a few channels read around the one on screen.</summary>
public sealed class ChannelLineupTests : IDisposable
{
    private readonly ScriptedSilo _silo = new();
    private readonly ManualTimeProvider _clock = new();
    private readonly List<Exception> _failures = [];
    private readonly TvLineup _channels;
    private readonly ChannelLineup _lineup;

    public ChannelLineupTests()
    {
        _channels = new TvLineup(_silo, 30);
        _lineup = new ChannelLineup(new LiveTvApi(_silo.Http), ScriptedSilo.Base, new ImmediateDispatcher(), _clock, _failures.Add);
    }

    public void Dispose() => _lineup.Dispose();

    [Fact]
    public void TheKeys_GoToTheChannelsBeside_AndReadOnBeforeTheyRunOut()
    {
        _lineup.From("c10");
        Assert.Equal(("c11", "c9"), (_lineup.Up?.Id, _lineup.Down?.Id));
        foreach (string id in new[] { "c11", "c12", "c13" })
        {
            _lineup.From(id);
        }
        Assert.Single(_channels.Asked);
        _lineup.From("c14");
        Assert.Equal((2, "c15"), (_channels.Asked.Count, _lineup.Up?.Id));
    }

    [Fact]
    public void AtAnEndOfTheLineup_TheKeysGoRound()
    {
        _lineup.From("c1");
        Assert.Equal(("c2", "c30"), (_lineup.Up?.Id, _lineup.Down?.Id));
        _lineup.From("c30");
        Assert.Equal(("c1", "c29"), (_lineup.Up?.Id, _lineup.Down?.Id));
    }

    [Fact]
    public void AChannelNoListHas_LeadsToTheFirst()
    {
        _lineup.From("hidden");
        Assert.Equal((true, "c1", "c1"), (_lineup.IsUnlisted, _lineup.Up?.Id, _lineup.Down?.Id));
        Assert.Empty(_failures);
    }

    [Fact]
    public void ALineupOfOneChannel_HasNowhereToGo()
    {
        _channels.Count = 1;
        _lineup.From("c1");
        Assert.Null(_lineup.Up);
        Assert.Null(_lineup.Down);
        Assert.Equal("c1", _lineup.First?.Id);
    }

    [Fact]
    public void ALineupThatCannotBeRead_IsAskedForAgain_AFewTimes()
    {
        _channels.Fails = true;
        _lineup.From("c10");
        Assert.Null(_lineup.Up);
        _clock.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal(2, _channels.Asked.Count);
        _channels.Fails = false;
        _clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal(("c11", 2), (_lineup.Up?.Id, _failures.Count));
    }

    [Fact]
    public void AnEndThatCannotBeRead_IsAskedForAgain()
    {
        _channels.FailsAtPlaces = true;
        _lineup.From("c30");
        Assert.Equal((null, "c29"), (_lineup.Up?.Id, _lineup.Down?.Id));

        _channels.FailsAtPlaces = false;
        _clock.Advance(TimeSpan.FromSeconds(2));

        Assert.Equal("c1", _lineup.Up?.Id);
    }

    [Fact]
    public async Task TheLastChannel_IsKeptPerDevice_AndSavedOnlyWhenItChanges()
    {
        var token = TestContext.Current.CancellationToken;
        var settings = new FakeProfileSettings();
        var last = new LastTvChannel(settings, new LogSink().For<LastTvChannel>());
        Assert.Null(await last.ReadAsync(token));
        settings.Set(LastTvChannel.Key, "\"c4\"", "profile_device");
        Assert.Equal("c4", await last.ReadAsync(token));
        await last.SaveAsync("c5", token);
        await last.SaveAsync("c5", token);
        Assert.Equal(["save tv.last_channel \"c5\" on the device"], settings.Writes);
        // What was just saved is newer than what the server says.
        Assert.Equal("c5", await last.ReadAsync(token));
        settings.Owner = ("srv1", "1", "8");
        Assert.Equal("c4", await last.ReadAsync(token));
    }

    [Fact]
    public async Task ALastChannelThatWasNotSaved_IsSavedTheNextTime()
    {
        var token = TestContext.Current.CancellationToken;
        var settings = new FakeProfileSettings { Refuses = true };
        var last = new LastTvChannel(settings, new LogSink().For<LastTvChannel>());
        await last.SaveAsync("c1", token);

        settings.Refuses = false;
        await last.SaveAsync("c1", token);
        await last.SaveAsync("c1", token);

        Assert.Equal(2, settings.Writes.Count);
    }

    [Fact]
    public async Task TheLastChannel_IsSavedAfterTheOneBefore_AndOnlyForItsProfile()
    {
        var token = TestContext.Current.CancellationToken;
        var settings = new FakeProfileSettings { Gate = new TaskCompletionSource() };
        var last = new LastTvChannel(settings, new LogSink().For<LastTvChannel>());
        Task[] saves = [last.SaveAsync("c1", token), last.SaveAsync("c2", token), last.SaveAsync("c3", token)];
        Assert.Equal(["save tv.last_channel \"c1\" on the device"], settings.Writes);

        settings.Gate.SetResult();
        await Task.WhenAll(saves);
        // The one in between was left again before its turn.
        Assert.Equal(["save tv.last_channel \"c1\" on the device", "save tv.last_channel \"c3\" on the device"], settings.Writes);

        settings.Gate = new TaskCompletionSource();
        saves = [last.SaveAsync("c4", token), last.SaveAsync("c5", token)];
        settings.Owner = ("srv1", "1", "8");
        settings.Gate.SetResult();
        await Task.WhenAll(saves);
        Assert.Equal("save tv.last_channel \"c4\" on the device", settings.Writes[^1]);
    }
}

/// <summary>Channels c1, c2, … of a lineup, answered around a channel or at a place as the server does.</summary>
internal sealed class TvLineup
{
    public TvLineup(ScriptedSilo silo, int count)
    {
        Count = count;
        silo.OnUrl(HttpMethod.Get, LiveTvHarness.ChannelsPath, async (url, token) =>
        {
            var answer = Answer(url);
            if (Gate is { } gate)
            {
                await gate.Task.WaitAsync(token);
            }
            return await answer();
        });
    }

    /// <summary>While set, the reads wait for it.</summary>
    public TaskCompletionSource? Gate { get; set; }

    /// <summary>The reads of a channel by its place fail; those around a channel do not.</summary>
    public bool FailsAtPlaces { get; set; }

    public int Count { get; set; }

    public bool Fails { get; set; }

    public List<string> Asked { get; } = [];

    private Func<Task<HttpResponseMessage>> Answer(Uri url)
    {
        Asked.Add(url.Query);
        var query = System.Web.HttpUtility.ParseQueryString(url.Query);
        if (Fails || (FailsAtPlaces && query["around"] is null))
        {
            return ScriptedSilo.Problem(500, "internal_error");
        }
        int limit = int.Parse(query["limit"]!, System.Globalization.CultureInfo.InvariantCulture);
        int offset = int.TryParse(query["offset"], out int asked) ? asked : 0;
        if (query["around"] is { } around)
        {
            if (!int.TryParse(around.AsSpan(1), out int number) || number > Count)
            {
                return ScriptedSilo.Problem(404, "not_found");
            }
            offset = Math.Clamp(number - 1 - limit / 2, 0, Math.Max(0, Count - limit));
        }
        var items = Enumerable.Range(offset + 1, Math.Clamp(Count - offset, 0, limit)).Select(n => TvPayloads.Channel($"c{n}", $"Channel {n}", $"{n}"));
        return ScriptedSilo.Json(HttpStatusCode.OK, $$"""
            {"items": [{{string.Join(", ", items)}}], "page": {"has_more": false}, "lineup_revision": "{{TvPayloads.Revision}}",
             "position": {"offset": {{offset}}, "total": {{Count}} } }
            """);
    }
}
