using System.Net;
using System.Text.Json;
using Granary.Core.Api;
using Granary.Core.Api.Subtitles;
using Granary.Tests.Auth;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;

namespace Granary.Tests.Api;

public sealed class SubtitleAiApiTests
{
    private const string Root = "api/v2/subtitles/ai/";
    private const string Receipt = """
        { "job": { "id": "9007199254740993", "media_file_id": "42", "kind": "translate", "source_index": 3,
          "target_language": "en", "status": "running", "progress": 0.25, "progress_message": "Translating",
          "result_subtitle_id": null }, "live_delivery_attached": false }
        """;
    private static readonly SubtitleAiViewer Viewer = new(ScriptedSilo.Base, "1", "7");
    private static readonly SubtitleAiRequest Request = new("42", "translate", 3, "es", "en", 3.25);
    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;
    private readonly ScriptedSilo _silo = new();

    [Fact]
    public async Task TheViewerOwnsEveryCall_AndIdsStayStrings()
    {
        _silo.On(HttpMethod.Get, Root + "status", ScriptedSilo.Json(HttpStatusCode.OK, """{"enabled":true,"transcribe_enabled":true}"""))
            .On(HttpMethod.Get, Root + "quota", ScriptedSilo.Json(HttpStatusCode.OK,
                """{"limited":true,"limit":5,"used":2,"remaining":3,"period":"week"}"""))
            .On(HttpMethod.Post, Root + "translate", ScriptedSilo.Json(HttpStatusCode.Accepted, Receipt))
            .On(HttpMethod.Post, Root + "jobs/9007199254740993/cancel", ScriptedSilo.NoContent())
            .On(HttpMethod.Get, Root + "jobs/9007199254740993", ScriptedSilo.Json(HttpStatusCode.OK, """
                {"job":{"id":"9007199254740993","media_file_id":"42","kind":"translate","source_index":3,
                  "status":"completed","progress":1,"result_subtitle_id":"9007199254740995"}}
                """));
        var api = new SubtitleAiApi(_silo.Http);

        var status = await api.GetStatusAsync(Viewer, Cancellation);
        var quota = await api.GetQuotaAsync(Viewer, Cancellation);
        var job = Assert.IsType<SubtitleAiJob>(await api.CreateAsync(Viewer, Request, Cancellation));
        await api.CancelAsync(Viewer, job.Id, Cancellation);
        var completed = await api.GetJobAsync(Viewer, job, Cancellation);

        Assert.True(status.Enabled && status.TranscribeEnabled);
        Assert.True(quota.Limited);
        Assert.Equal((5, 3, "week"), (quota.Limit, quota.Remaining, quota.Period));
        Assert.Equal(("9007199254740993", "42", "running", 0.25, "Translating"),
            (job.Id, job.MediaFileId, job.Status, job.Progress, job.ProgressMessage));
        Assert.Equal("9007199254740995", completed.ResultSubtitleId);
        Assert.All(_silo.Sent, sent => Assert.Equal((SiloAuth.Profile, "1", "7"), (sent.Auth, sent.AsAccount, sent.AsProfile)));
        Assert.Equal("""{"media_file_id":"42","kind":"translate","source_index":3,"source_language":"es","target_language":"en","start_position":3.25}""",
            _silo.Sent[2].Body);
        Assert.Null(_silo.Sent[3].Body);
    }

    [Fact]
    public async Task A401_NeverReplaysCreation_EvenWithARefreshAvailable()
    {
        var pipeline = new AuthPipeline();
        var server = await pipeline.AddServerAsync();
        await pipeline.SignInAsync(server, profileId: "7");
        pipeline.Server.Intercept = r => r.Path.EndsWith("/translate", StringComparison.Ordinal)
            ? FakeSiloServer.Json(401, "{}") : null;
        var api = new SubtitleAiApi(pipeline.Http);

        var failure = await Assert.ThrowsAsync<SiloApiException>(() => api.CreateAsync(Viewer with { Server = server.BaseUri }, Request, Cancellation));

        Assert.Equal(401, failure.Status);
        Assert.Single(pipeline.Server.Requests);
    }

    [Theory]
    [InlineData("\"42\"", "\"43\"")]
    [InlineData("\"translate\"", "\"transcribe\"")]
    [InlineData("index\": 3", "index\": 1")]
    [InlineData("\"9007199254740993\"", "\"../bad\"")]
    [InlineData("0.25", "10")]
    [InlineData("\"running\"", "\"completed\"")]
    [InlineData("\"running\"", "\"unknown\"")]
    public async Task AnInvalidReceipt_IsNeverFollowedOrSentAgain(string before, string after)
    {
        _silo.On(HttpMethod.Post, Root + "translate", ScriptedSilo.Json(HttpStatusCode.Accepted, Receipt.Replace(before, after, StringComparison.Ordinal)));
        var api = new SubtitleAiApi(_silo.Http);

        await Assert.ThrowsAsync<JsonException>(() => api.CreateAsync(Viewer, Request, Cancellation));

        Assert.True(api.IsHeld(Viewer, Request));
        Assert.Null(await api.CreateAsync(Viewer, Request with { StartPosition = 15 }, Cancellation));
        Assert.Single(_silo.Sent);
    }

    [Fact]
    public async Task AReadOfAnotherJob_IsRejected()
    {
        _silo.On(HttpMethod.Post, Root + "translate", ScriptedSilo.Json(HttpStatusCode.Accepted, Receipt))
            .On(HttpMethod.Get, Root + "jobs/9007199254740993", ScriptedSilo.Json(HttpStatusCode.OK,
                Receipt.Replace("9007199254740993", "2", StringComparison.Ordinal)));
        var api = new SubtitleAiApi(_silo.Http);
        var job = Assert.IsType<SubtitleAiJob>(await api.CreateAsync(Viewer, Request, Cancellation));

        await Assert.ThrowsAsync<JsonException>(() => api.GetJobAsync(Viewer, job, Cancellation));
    }

    [Fact]
    public async Task ASecondPlayer_CannotRepeatAnInFlightSubmission()
    {
        var reply = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _silo.On(HttpMethod.Post, Root + "translate", () => reply.Task);
        var api = new SubtitleAiApi(_silo.Http);

        var first = api.CreateAsync(Viewer, Request, Cancellation);
        Assert.Null(await api.CreateAsync(Viewer, Request with { StartPosition = 75 }, Cancellation));
        reply.SetResult(await ScriptedSilo.Json(HttpStatusCode.Accepted, Receipt)());

        Assert.NotNull(await first);
        Assert.Single(_silo.Sent);
    }

    [Fact]
    public async Task AnUncertainRequest_IsHeldAcrossSeeks_UntilExplicitlyDiscarded()
    {
        _silo.On(HttpMethod.Post, Root + "translate", ScriptedSilo.NetworkError(), ScriptedSilo.Json(HttpStatusCode.Accepted, Receipt));
        var api = new SubtitleAiApi(_silo.Http);

        await Assert.ThrowsAsync<HttpRequestException>(() => api.CreateAsync(Viewer, Request, Cancellation));
        Assert.Null(await api.CreateAsync(Viewer, Request with { StartPosition = 75 }, Cancellation));
        Assert.Single(_silo.Sent);
        Assert.False(api.IsHeld(Viewer with { ProfileId = "8" }, Request));
        Assert.False(api.IsHeld(Viewer, Request with { MediaFileId = "43" }));

        api.DiscardHeld(Viewer, Request);
        Assert.NotNull(await api.CreateAsync(Viewer, Request, Cancellation));
        Assert.Equal(2, _silo.Sent.Count);
    }
}
