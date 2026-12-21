using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Granary.Core.Api;
using Granary.Core.Api.Issues;
using Granary.Core.Issues;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Issues;
using Granary.Tests.Browse;
using Granary.Tests.Profiles;

namespace Granary.Tests.Issues;

/// <summary>
/// "Report an issue" on a title's page and its dialog, as the web's ActionBar.tsx and ReportProblemDialog.tsx and in their
/// words (docs/issues-api.md in silo-server).
/// </summary>
public sealed class ReportProblemTests
{
    private const string StatusPath = "api/v2/issues/status";
    private const string IssuesPath = "api/v2/issues";
    private const string Available =
        """{ "state": "available", "allowed": true, "categories": ["video", "audio", "subtitles", "metadata", "version", "other"], "comments_supported": true, "shared_with_tracker": false }""";
    private const string WithTracker =
        """{ "state": "available", "allowed": true, "categories": ["video", "audio"], "comments_supported": true, "shared_with_tracker": true }""";
    private const string Disabled = """{ "state": "disabled", "allowed": false, "categories": [], "comments_supported": false, "shared_with_tracker": false }""";
    private const string NotAllowed = """{ "state": "available", "allowed": false, "categories": ["video"], "comments_supported": true, "shared_with_tracker": false }""";
    private const string Created =
        """{ "id": "r1", "issue_id": "i1", "status": "open", "category": "audio", "receipt": false, "created_at": "2026-11-28T00:00:00Z", "updated_at": "2026-11-28T00:00:00Z" }""";

    private readonly ItemDetailFixture _page = new();
    private readonly IssueReporting _reporting;

    public ReportProblemTests()
    {
        _reporting = new IssueReporting(_page.Session, new IssuesApi(_page.Silo.Http), _page.Clock, _page.Logs.For<IssueReporting>());
    }

    private static Func<Task<HttpResponseMessage>> Ok(string json) => ScriptedSilo.Json(HttpStatusCode.OK, json);

    private int StatusReads => _page.Silo.SentTo(HttpMethod.Get, StatusPath).Count;

    private IReadOnlyList<SentRequest> Posts => _page.Silo.SentTo(HttpMethod.Post, IssuesPath);

    private JsonElement Body(int index = -1)
    {
        var posts = Posts;
        return JsonDocument.Parse(posts[index < 0 ? posts.Count + index : index].Body!).RootElement;
    }

    private ReportProblemViewModel Dialog() =>
        new(_reporting, new IssuesApi(_page.Silo.Http), _page.Session, _page.Logs.For<ReportProblemViewModel>());

    private async Task<(ItemDetailViewModel Page, ReportProblemViewModel Dialog)> AttachAsync(Func<ItemDetailFixture> load, string id, params string[] statuses)
    {
        _page.Silo.On(HttpMethod.Get, StatusPath, [.. statuses.Select(Ok)]);
        load();
        var page = await _page.LoadAsync(id);
        var dialog = Dialog();
        dialog.Attach(page);
        await dialog.Refreshing;
        return (page, dialog);
    }

    private async Task<ReportProblemViewModel> OpenAsync(Func<ItemDetailFixture> load, string id, params string[] statuses)
    {
        var (_, dialog) = await AttachAsync(load, id, statuses);
        Assert.True(dialog.Open());
        await dialog.Opening;
        return dialog;
    }

    private Task<ReportProblemViewModel> OpenMovieAsync(params string[] statuses) =>
        OpenAsync(_page.Movie, ItemDetailPayloads.MovieId, statuses.Length == 0 ? [Available] : statuses);

    // The movie with a second file, a Director's Cut in 2160p HEVC.
    private ItemDetailFixture TwoVersions()
    {
        var movie = JsonNode.Parse(ItemDetailPayloads.Movie)!;
        movie["versions"]!.AsArray().Add(new JsonObject
        {
            ["file_id"] = "302",
            ["file_name"] = "Masterplan.DC.mkv",
            ["resolution"] = "2160p",
            ["codec_video"] = "hevc",
            ["container"] = "mkv",
            ["edition_raw"] = "Director's Cut",
            ["file_size"] = 1,
        });
        return _page.Get(ItemDetailFixture.ItemPath(ItemDetailPayloads.MovieId), ItemDetailFixture.Ok(movie.ToJsonString()))
            .Get(ItemDetailFixture.SimilarPath(ItemDetailPayloads.MovieId), ItemDetailFixture.Ok(ItemDetailPayloads.MovieSimilar));
    }

    private static void Choose(ReportProblemViewModel dialog, string category) =>
        dialog.ChooseCategoryCommand.Execute(dialog.Categories.Single(c => c.Value == category));

    [Fact]
    public async Task TheEntry_Shows_WhileTheServerTakesReportsFromTheViewer()
    {
        var (_, dialog) = await AttachAsync(_page.Movie, ItemDetailPayloads.MovieId, Available);

        Assert.True(dialog.IsOffered);
        Assert.Equal("Report an issue", ReportProblemViewModel.EntryLabel);
    }

    [Theory]
    [InlineData(Disabled)]
    [InlineData(NotAllowed)]
    public async Task TheEntry_StaysHidden_WhileReportingIsOffOrNotTheViewers(string status)
    {
        var (_, dialog) = await AttachAsync(_page.Movie, ItemDetailPayloads.MovieId, status);

        Assert.False(dialog.IsOffered);
        Assert.False(dialog.Open());
    }

    [Theory]
    [InlineData(404, ProblemCodes.NotFound)]
    [InlineData(409, "capability_disabled")]
    public async Task TheEntry_StaysHidden_OnAServerWithoutReportingOrWithItTurnedOff(int status, string code)
    {
        _page.Silo.On(HttpMethod.Get, StatusPath, ScriptedSilo.Problem(status, code));
        _page.Movie();
        var page = await _page.LoadAsync(ItemDetailPayloads.MovieId);
        var dialog = Dialog();

        dialog.Attach(page);
        await dialog.Refreshing;

        Assert.False(dialog.IsOffered);
    }

    [Fact]
    public async Task TheStatus_IsReadOncePerProfile_UntilItIsFiveMinutesOld()
    {
        var (page, first) = await AttachAsync(_page.Movie, ItemDetailPayloads.MovieId, Available);
        var second = Dialog();
        second.Attach(page);
        await second.Refreshing;
        Assert.Equal(1, StatusReads);

        _page.Clock.Advance(TimeSpan.FromMinutes(5));
        var third = Dialog();
        third.Attach(page);
        await third.Refreshing;

        Assert.Equal(2, StatusReads);
        Assert.True(first.IsOffered && second.IsOffered && third.IsOffered);
    }

    [Fact]
    public async Task Opening_ReadsTheStatusAgain_AndSaysWhenTheReportAlsoGoesToTheTracker()
    {
        var dialog = await OpenMovieAsync(Available, WithTracker);

        Assert.Equal(2, StatusReads);
        Assert.Equal(
            "Only you and the admins can see your report in Silo. It's also sent, with your name, to the issue tracker the admins use.",
            dialog.Intro);
        Assert.Equal(["Video", "Audio"], dialog.Categories.Select(c => c.Label));
    }

    [Fact]
    public async Task TheDialog_NamesTheTitle_AndOffersTheServersCategoriesInItsOrder()
    {
        var dialog = await OpenMovieAsync(
            """{ "state": "available", "allowed": true, "categories": ["audio", "video", "chapters", "other"], "shared_with_tracker": false }""");

        Assert.Equal("Masterplan", dialog.Subject);
        Assert.Equal("Report an issue", dialog.Title);
        Assert.Equal("Only you and the admins can see your report.", dialog.Intro);
        Assert.Equal("Details about this title are included. Only you and the admins can see your report.", dialog.Disclosure);
        // One this client doesn't know reads as Other, once.
        Assert.Equal(["Audio", "Video", "Other"], dialog.Categories.Select(c => c.Label));
        Assert.Equal("What's wrong?", dialog.CategoryHeading);
        Assert.False(dialog.ShowsVersions);
    }

    [Fact]
    public async Task AnEpisode_IsNamedWithItsSeriesAndCode()
    {
        var dialog = await OpenAsync(_page.Episode, ItemDetailPayloads.EpisodeId, Available);

        Assert.Equal("Lupin · S03E01 · Chapter 1", dialog.Subject);
    }

    [Fact]
    public async Task ASeason_IsNamedWithItsSeries()
    {
        var dialog = await OpenAsync(_page.Season, ItemDetailPayloads.Season3Id, Available);

        Assert.Equal("Lupin · Season 3", dialog.Subject);
    }

    [Fact]
    public async Task Send_WaitsForACategory()
    {
        var dialog = await OpenMovieAsync();
        Assert.False(dialog.SendCommand.CanExecute(null));
        Assert.Equal("Report issue", dialog.SendLabel);

        Choose(dialog, IssueCategories.Audio);

        Assert.True(dialog.Categories.Single(c => c.Value == IssueCategories.Audio).IsSelected);
        Assert.True(dialog.SendCommand.CanExecute(null));
    }

    [Fact]
    public async Task Send_WaitsForAFreshStatus_AndAFailedReadCanBeTriedAgain()
    {
        _page.Silo.On(HttpMethod.Get, StatusPath, Ok(Available), ScriptedSilo.NetworkError(), Ok(WithTracker));
        _page.Movie();
        var page = await _page.LoadAsync(ItemDetailPayloads.MovieId);
        var dialog = Dialog();
        dialog.Attach(page);
        await dialog.Refreshing;
        Assert.True(dialog.Open());
        await dialog.Opening;
        Choose(dialog, IssueCategories.Audio);

        Assert.True(dialog.HasStatusError);
        Assert.Equal(LibraryErrors.Unreachable, dialog.StatusError);
        Assert.False(dialog.SendCommand.CanExecute(null));

        await dialog.RetryStatusCommand.ExecuteAsync(null);

        Assert.False(dialog.HasStatusError);
        Assert.Contains("issue tracker", dialog.Intro, StringComparison.Ordinal);
        Assert.True(dialog.SendCommand.CanExecute(null));
    }

    [Fact]
    public async Task AFreshStatusSayingReportingIsOff_ClosesTheDialog_AndHidesTheEntry()
    {
        var dialog = await OpenMovieAsync(Available, Disabled);

        Assert.True(dialog.IsDone);
        Assert.False(dialog.IsOffered);
    }

    [Fact]
    public async Task Other_NeedsDetails()
    {
        var dialog = await OpenMovieAsync();
        Assert.Equal("Details (optional)", dialog.NoteLabel);
        Assert.Equal("For example, the audio is out of sync after the opening credits", dialog.NotePlaceholder);

        Choose(dialog, IssueCategories.Other);

        Assert.Equal("Details", dialog.NoteLabel);
        Assert.True(dialog.ShowsNoteHint);
        Assert.Equal("Describe the issue to report it under Other.", dialog.NoteHint);
        Assert.False(dialog.SendCommand.CanExecute(null));

        dialog.Note = "   ";
        Assert.False(dialog.SendCommand.CanExecute(null));
        dialog.Note = "The ending is missing.";

        Assert.False(dialog.ShowsNoteHint);
        Assert.True(dialog.SendCommand.CanExecute(null));
    }

    [Fact]
    public async Task ANoteOverTheLimit_CannotBeSent()
    {
        var dialog = await OpenMovieAsync();
        Choose(dialog, IssueCategories.Video);

        dialog.Note = new string('a', IssueReportCreate.DescriptionMax + 1);

        Assert.True(dialog.NoteIsTooLong);
        Assert.Equal("Keep it under 2000 characters.", dialog.NoteTooLongText);
        Assert.False(dialog.SendCommand.CanExecute(null));

        dialog.Note = new string('a', IssueReportCreate.DescriptionMax);
        Assert.True(dialog.SendCommand.CanExecute(null));
    }

    [Fact]
    public async Task AValidReport_PostsTheTitleCategoryAndNote_AsTheProfileItWasOpenedFor()
    {
        _page.Silo.On(HttpMethod.Post, IssuesPath, ScriptedSilo.Json(HttpStatusCode.Created, Created));
        var dialog = await OpenMovieAsync();
        Choose(dialog, IssueCategories.Audio);
        dialog.Note = "  Out of sync after the opening credits.  ";

        await dialog.SendCommand.ExecuteAsync(null);

        var post = Assert.Single(Posts);
        Assert.Equal("7", post.AsProfile);
        var body = Body();
        Assert.True(Guid.TryParse(body.GetProperty("submission_id").GetString(), out _));
        Assert.Equal("movie", body.GetProperty("target").GetProperty("kind").GetString());
        Assert.Equal(ItemDetailPayloads.MovieId, body.GetProperty("target").GetProperty("content_id").GetString());
        Assert.Equal("audio", body.GetProperty("category").GetString());
        Assert.Equal("Out of sync after the opening credits.", body.GetProperty("description").GetString());
        // One version: the server records it either way.
        Assert.False(body.TryGetProperty("media_file_id", out _));
        Assert.False(body.TryGetProperty("position_ms", out _));
        Assert.False(body.TryGetProperty("playback_session_id", out _));
        Assert.False(body.TryGetProperty("client_observations", out _));
        Assert.True(dialog.IsSent);
        Assert.Equal("Issue reported", dialog.SentTitle);
        Assert.Equal("Thanks. You'll be notified when an admin replies or updates it.", dialog.SentText);
        Assert.False(dialog.IsDone);
    }

    [Fact]
    public async Task ANoteOfSpaces_IsLeftOut()
    {
        _page.Silo.On(HttpMethod.Post, IssuesPath, ScriptedSilo.Json(HttpStatusCode.Created, Created));
        var dialog = await OpenMovieAsync();
        Choose(dialog, IssueCategories.Video);
        dialog.Note = "   ";

        await dialog.SendCommand.ExecuteAsync(null);

        Assert.False(Body().TryGetProperty("description", out _));
    }

    [Fact]
    public async Task TwoVersions_OfferAllOrOne_StartingOnTheOnePickedOnThePage()
    {
        _page.Silo.On(HttpMethod.Post, IssuesPath, ScriptedSilo.Json(HttpStatusCode.Created, Created));
        var (page, dialog) = await AttachAsync(TwoVersions, ItemDetailPayloads.MovieId, Available);
        Assert.True(dialog.Open());
        await dialog.Opening;

        Assert.True(dialog.ShowsVersions);
        Assert.Equal("Version", dialog.VersionLabel);
        Assert.Equal(["All versions", "1080p · H264 · EAC3", "Director's Cut · 2160p · HEVC"], dialog.Versions.Select(v => v.Label));
        Assert.Equal(0, dialog.VersionIndex);
        // The list clearing its selection while its items change means all versions.
        dialog.VersionIndex = -1;
        Assert.Equal(0, dialog.VersionIndex);

        dialog.VersionIndex = 2;
        Choose(dialog, IssueCategories.Version);
        await dialog.SendCommand.ExecuteAsync(null);
        Assert.Equal("302", Body().GetProperty("media_file_id").GetString());

        // Picked on the page, the report starts on it.
        page.SelectVersionCommand.Execute(page.Pickers.Versions.Single(v => v.FileId == "301"));
        dialog.FinishCommand.Execute(null);
        Assert.True(dialog.Open());
        await dialog.Opening;
        Assert.Equal(1, dialog.VersionIndex);

        dialog.VersionIndex = 0;
        Choose(dialog, IssueCategories.Version);
        await dialog.SendCommand.ExecuteAsync(null);
        Assert.False(Body().TryGetProperty("media_file_id", out _));
    }

    [Fact]
    public async Task AnEpisodeWithTwoFiles_OffersThemToo_AndSendsThePickedOne()
    {
        _page.Silo.On(HttpMethod.Post, IssuesPath, ScriptedSilo.Json(HttpStatusCode.Created, Created));
        var dialog = await OpenAsync(_page.Episode, ItemDetailPayloads.EpisodeId, Available);
        Choose(dialog, IssueCategories.Subtitles);

        Assert.True(dialog.ShowsVersions);
        Assert.Equal(["All versions", "901", "902"], dialog.Versions.Select(v => v.FileId ?? v.Label));
        Assert.StartsWith("Director's Cut · 1080p", dialog.Versions[2].Label, StringComparison.Ordinal);
        Assert.Equal(0, dialog.VersionIndex);
        dialog.VersionIndex = 2;
        await dialog.SendCommand.ExecuteAsync(null);

        var body = Body();
        Assert.Equal("episode", body.GetProperty("target").GetProperty("kind").GetString());
        Assert.Equal(ItemDetailPayloads.EpisodeId, body.GetProperty("target").GetProperty("content_id").GetString());
        Assert.Equal("902", body.GetProperty("media_file_id").GetString());
    }

    [Fact]
    public async Task ASeries_IsReportedWithoutAVersion()
    {
        _page.Silo.On(HttpMethod.Post, IssuesPath, ScriptedSilo.Json(HttpStatusCode.Created, Created));
        var dialog = await OpenAsync(() => _page.Series(), ItemDetailPayloads.SeriesId, Available);
        Choose(dialog, IssueCategories.Metadata);

        Assert.False(dialog.ShowsVersions);
        Assert.Equal("Lupin", dialog.Subject);
        await dialog.SendCommand.ExecuteAsync(null);

        Assert.Equal("series", Body().GetProperty("target").GetProperty("kind").GetString());
        Assert.False(Body().TryGetProperty("media_file_id", out _));
    }

    [Fact]
    public async Task WhileTheReportIsOnItsWay_TheFormTakesNoChanges()
    {
        var (held, gate) = ItemDetailFixture.Held();
        _page.Silo.On(HttpMethod.Post, IssuesPath, held);
        var dialog = await OpenMovieAsync();
        Choose(dialog, IssueCategories.Audio);

        var sending = dialog.SendCommand.ExecuteAsync(null);
        Assert.True(dialog.IsSending);
        Assert.False(dialog.IsEditable);
        Assert.Equal("Sending…", dialog.SendLabel);
        Assert.False(dialog.SendCommand.CanExecute(null));
        Choose(dialog, IssueCategories.Video);
        Assert.Equal(IssueCategories.Audio, dialog.Category);

        gate.SetResult(new HttpResponseMessage(HttpStatusCode.Created) { Content = new StringContent(Created) });
        await sending;
        Assert.True(dialog.IsSent);
    }

    [Fact]
    public async Task ARetryOfTheSameReport_KeepsItsSubmissionId_AndAChangedOneGetsANewOne()
    {
        _page.Silo.On(HttpMethod.Post, IssuesPath, ScriptedSilo.Problem(500, "internal_error"), ScriptedSilo.Problem(500, "internal_error"),
            ScriptedSilo.Json(HttpStatusCode.Created, Created));
        var dialog = await OpenMovieAsync();
        Choose(dialog, IssueCategories.Audio);

        await dialog.SendCommand.ExecuteAsync(null);
        await dialog.SendCommand.ExecuteAsync(null);
        dialog.Note = "From the start.";
        await dialog.SendCommand.ExecuteAsync(null);

        string? first = Body(0).GetProperty("submission_id").GetString();
        Assert.Equal(first, Body(1).GetProperty("submission_id").GetString());
        Assert.NotEqual(first, Body(2).GetProperty("submission_id").GetString());
        Assert.True(dialog.IsSent);
    }

    [Theory]
    [InlineData(429, ProblemCodes.RateLimited, 3600, "You can't report more issues right now. Try again later.")]
    [InlineData(429, ProblemCodes.RateLimited, null, "You have too many open issues. You can report more once some are resolved.")]
    [InlineData(404, ProblemCodes.NotFound, null, "This title isn't available to you anymore.")]
    [InlineData(500, "internal_error", null, "Couldn't report this issue. Try again.")]
    public async Task ARefusal_IsExplained_AndKeepsTheDialogWithTheReport(int status, string code, int? retryAfterSeconds, string message)
    {
        TimeSpan? retryAfter = retryAfterSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : null;
        _page.Silo.On(HttpMethod.Post, IssuesPath, ScriptedSilo.Problem(status, code, retryAfter));
        var dialog = await OpenMovieAsync();
        Choose(dialog, IssueCategories.Audio);
        dialog.Note = "Out of sync.";

        await dialog.SendCommand.ExecuteAsync(null);

        // Sent once: nothing tries again by itself.
        Assert.Single(Posts);
        Assert.Equal(message, dialog.Error);
        Assert.True(dialog.HasError);
        Assert.False(dialog.IsSent);
        Assert.False(dialog.IsDone);
        Assert.Equal("Out of sync.", dialog.Note);
        Assert.True(dialog.SendCommand.CanExecute(null));
    }

    [Fact]
    public async Task AnUnreachableServer_IsSaidAsEverywhere()
    {
        _page.Silo.On(HttpMethod.Post, IssuesPath, ScriptedSilo.NetworkError());
        var dialog = await OpenMovieAsync();
        Choose(dialog, IssueCategories.Audio);

        await dialog.SendCommand.ExecuteAsync(null);

        Assert.Equal(LibraryErrors.Unreachable, dialog.Error);
        Assert.False(dialog.IsSent);
    }

    [Fact]
    public async Task ReportingTurnedOffMeanwhile_IsSaid_AndTheEntryGoes()
    {
        _page.Silo.On(HttpMethod.Post, IssuesPath, ScriptedSilo.Problem(409, "capability_disabled"));
        var dialog = await OpenMovieAsync();
        Choose(dialog, IssueCategories.Audio);

        await dialog.SendCommand.ExecuteAsync(null);

        Assert.Equal("Issues are turned off on this server.", dialog.Error);
        Assert.False(dialog.IsOffered);
    }

    [Fact]
    public async Task ARefusalAnsweredAfterAProfileSwitch_DoesNotTurnReportingOffForTheNewProfile()
    {
        // Cancel closes the dialog without stopping the send; the refusal is about the profile it was sent as.
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _page.Silo.On(HttpMethod.Post, IssuesPath, async () =>
        {
            await gate.Task;
            return await ScriptedSilo.Problem(409, "capability_disabled")();
        });
        var dialog = await OpenMovieAsync();
        Choose(dialog, IssueCategories.Audio);
        var sending = dialog.SendCommand.ExecuteAsync(null);
        dialog.FinishCommand.Execute(null);
        _page.Session.ProfileId = "8";

        gate.SetResult();
        await sending;

        Assert.Null(_reporting.Status);
    }

    [Fact]
    public async Task AReportOpenedForAnotherProfile_IsNotSent()
    {
        var dialog = await OpenMovieAsync();
        Choose(dialog, IssueCategories.Audio);
        _page.Session.ProfileId = "8";

        await dialog.SendCommand.ExecuteAsync(null);

        Assert.Empty(Posts);
        Assert.True(dialog.IsDone);
    }

    [Fact]
    public async Task EachOpening_StartsANewReport()
    {
        var dialog = await OpenMovieAsync();
        Choose(dialog, IssueCategories.Other);
        dialog.Note = "Something.";
        dialog.FinishCommand.Execute(null);
        Assert.True(dialog.IsDone);

        Assert.True(dialog.Open());
        await dialog.Opening;

        Assert.False(dialog.IsDone);
        Assert.Equal("", dialog.Note);
        Assert.DoesNotContain(dialog.Categories, c => c.IsSelected);
    }
}
