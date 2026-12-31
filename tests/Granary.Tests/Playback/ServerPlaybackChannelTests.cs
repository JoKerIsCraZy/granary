using Granary.Core.Playback;
using Granary.Tests.Profiles;
using static Granary.Tests.Playback.ServerPlaybackFixture;

namespace Granary.Tests.Playback;

/// <summary>
/// A channel's program whose version the server changes while it plays. Every version ends with the slot, so in one of another
/// length the channel is at another second, and the server moves the position (silo-server <c>alignEndV3</c>).
/// </summary>
public sealed class ServerPlaybackChannelTests
{
    private readonly ServerPlaybackFixture _fixture = new();

    // The channel's file 42 is 10200 s long; the title has another one as well.
    private async Task<ServerPlayback> PlayingAsync(int otherLength)
    {
        _fixture.Silo.On(HttpMethod.Get, "api/v2/watch/" + MovieId, Ok(ServerPlaybackSettingsTests.TwoFiles
            .Replace("\"file_size\": 2048, \"duration_seconds\": 10200", $"\"file_size\": 2048, \"duration_seconds\": {otherLength}", StringComparison.Ordinal)));
        _fixture.Silo.On(HttpMethod.Post, StartPath, Created(Plan("42", 600)));
        var playback = await _fixture.StartAsync(PlayRequest.OnChannel(MovieId, new ChannelProgram("42", () => 600)));
        _fixture.Engine.RaiseState(Frame(600));
        return playback;
    }

    private static string Plan(string file, double start) => PlaybackPayloads.StartOpaqueIds
        .Replace("\"effective_media_file_id\": \"42\"", $"\"effective_media_file_id\": \"{file}\"", StringComparison.Ordinal)
        .Replace("\"plan_attempt_key\": \"v3:f0144c47fa349e3e\"", $"\"plan_attempt_key\": \"v3:{file}\"", StringComparison.Ordinal)
        .Replace("_start_seconds\": 12.5", $"_start_seconds\": {start}", StringComparison.Ordinal);

    [Theory]
    [InlineData(10260, 680)]
    [InlineData(10140, 560)]
    [InlineData(9000, 0)]
    public async Task AnotherVersionInAReplan_StartsWhereTheServerMovedIt(int length, double moved)
    {
        var playback = await PlayingAsync(length);
        _fixture.Engine.RaiseState(Frame(620));
        _fixture.Silo.On(HttpMethod.Post, ReplanPath, Ok(Plan("43", moved)));

        playback.SelectQuality("720p-medium");
        await playback.Recovery;

        Assert.Equal(620, _fixture.Body(HttpMethod.Post, ReplanPath).GetProperty("position_seconds").GetDouble());
        Assert.Equal("43", playback.PlayingFileId);
        Assert.Equal(TimeSpan.FromSeconds(moved), _fixture.Engine.Loaded[^1].Start);
    }

    [Fact]
    public async Task TheSameVersionInAReplan_GoesOnWhereTheViewerIs()
    {
        var playback = await PlayingAsync(10260);
        _fixture.Engine.RaiseState(Frame(620));
        _fixture.Silo.On(HttpMethod.Post, ReplanPath, Ok(Plan("42", 600)));

        playback.SelectQuality("720p-medium");
        await playback.Recovery;

        Assert.Equal(TimeSpan.FromSeconds(620), _fixture.Engine.Loaded[^1].Start);
    }

    [Fact]
    public async Task ATitleOfTheLibrary_GoesOnWhereTheViewerIs_InAnyVersion()
    {
        _fixture.Silo.On(HttpMethod.Get, "api/v2/watch/" + MovieId, Ok(ServerPlaybackSettingsTests.TwoFiles));
        var playback = await _fixture.PlayingAsync();
        _fixture.Engine.RaiseState(Frame(620));
        _fixture.Silo.On(HttpMethod.Post, ReplanPath, Ok(Plan("43", 600)));

        playback.SelectQuality("720p-medium");
        await playback.Recovery;

        Assert.Equal(TimeSpan.FromSeconds(620), _fixture.Engine.Loaded[^1].Start);
    }

    [Fact]
    public async Task ASeekMadeMeanwhile_GoesToTheSameMomentInTheOtherVersion()
    {
        var playback = await PlayingAsync(10260);
        _fixture.Engine.RaiseState(Frame(620));
        var answer = new TaskCompletionSource<HttpResponseMessage>();
        _fixture.Silo.On(HttpMethod.Post, ReplanPath, () => answer.Task);
        playback.SelectQuality("720p-medium");
        playback.Seek(300);
        answer.SetResult(await Ok(Plan("43", 680))());
        await playback.Recovery;

        _fixture.Engine.RaiseState(Frame(680));

        Assert.Equal(TimeSpan.FromSeconds(360), _fixture.Engine.Seeks[^1]);
    }

    [Fact]
    public async Task ANewAttempt_GoesOnWithTheChannel_WhereTheVersionsLengthIsNotKnown()
    {
        var playback = await PlayingAsync(0);
        _fixture.Engine.RaiseState(Frame(620));
        _fixture.Silo.On(HttpMethod.Post, ReplanPath, Ok(Plan("43", 680)), ScriptedSilo.Problem(404, "not_found"));
        playback.SelectQuality("720p-medium");
        await playback.Recovery;
        _fixture.Engine.RaiseState(Frame(690));

        playback.SelectQuality("1080p-high");
        await playback.Recovery;

        Assert.Equal(600, _fixture.Body(HttpMethod.Post, StartPath, 1).GetProperty("start_position").GetDouble());
    }

    [Theory]
    [InlineData(10260, 680, 630)]
    [InlineData(10140, 560, 630)]
    public async Task ANewAttempt_AsksForTheChannelsFile_AtThePositionInThatFile(int length, double moved, double asked)
    {
        var playback = await PlayingAsync(length);
        _fixture.Engine.RaiseState(Frame(620));
        _fixture.Silo.On(HttpMethod.Post, ReplanPath, Ok(Plan("43", moved)), ScriptedSilo.Problem(404, "not_found"));
        playback.SelectQuality("720p-medium");
        await playback.Recovery;
        _fixture.Engine.RaiseState(Frame(moved + 10));

        playback.SelectQuality("1080p-high");
        await playback.Recovery;

        var start = _fixture.Body(HttpMethod.Post, StartPath, 1);
        Assert.Equal(("42", asked), (start.GetProperty("file_id").GetString(), start.GetProperty("start_position").GetDouble()));
    }
}
