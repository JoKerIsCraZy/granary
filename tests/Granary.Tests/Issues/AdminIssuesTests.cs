using System.Text.Json;
using Granary.Core.Api;
using Granary.Tests.Profiles;
using static Granary.Tests.Issues.IssueQueueFixture;

namespace Granary.Tests.Issues;

public sealed class AdminIssuesTests
{
    private readonly IssueQueueFixture _fixture = new();

    [Fact]
    public async Task Menu_OnlyReadsCounts_KeepsThemBetweenPages_AndClearsTheQueueWhenLeaving()
    {
        var page = _fixture.Admin();
        await page.OpenMenuAsync();
        Assert.True(page.IsAvailable);
        Assert.True(page.HasOpen);
        Assert.Equal("2", page.OpenLabel);
        Assert.Empty(_fixture.Silo.SentTo(HttpMethod.Get, Queue));
        await page.EnterQueueAsync();
        await page.SearchAsync("private", "video");
        await page.ShowAsync("i1");
        page.Message = "not sent";

        page.LeaveQueue();
        Assert.True(page.IsAvailable);
        Assert.Empty(page.Rows);
        Assert.Empty(page.Reports);
        Assert.Empty(page.Message);
        await page.ShowAsync("i1");
        await page.RefreshCommand.ExecuteAsync(null);
        Assert.Empty(page.Reports);
        Assert.Empty(page.Rows);
        await page.EnterQueueAsync();
        Assert.Equal("?status=open&limit=25", _fixture.Silo.SentTo(HttpMethod.Get, Queue)[^1].Uri.Query);
        _fixture.Session.ProfileId = "8";
        _fixture.Session.RaiseChanged();
        Assert.False(page.IsAvailable);
        Assert.False(page.HasOpen);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AdminQueue_StopsBeforeReadingReports_ForAnotherProfileOrANonAdmin(bool admin)
    {
        _fixture.Silo.On(HttpMethod.Get, "api/v2/profiles", Ok("""{"items":[{"id":"7","is_primary":false}]}"""));
        var page = _fixture.Admin(admin);
        await page.OpenAsync();
        Assert.False(page.IsAvailable);
        Assert.Empty(page.Rows);
        Assert.DoesNotContain(_fixture.Silo.Sent, r => r.Uri.AbsolutePath.Contains("admin", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CountsAndFilters_AreFromTheAdminQueue_WithANewCursorForEachSearch()
    {
        var page = _fixture.Admin();
        await page.OpenAsync();
        Assert.True(page.IsAvailable);
        Assert.Equal(2, page.OpenCount);
        Assert.Equal("Moon (2009)", Assert.Single(page.Rows).Title);
        Assert.Equal("Too quiet", page.Rows[0].Summary);

        await page.FilterAsync("dismissed");
        await page.SearchAsync("  A + B & C  ", "audio");

        var reads = _fixture.Silo.SentTo(HttpMethod.Get, Queue);
        Assert.Equal("?status=open&limit=25", reads[0].Uri.Query);
        Assert.Equal("?status=dismissed&category=audio&q=A%20%2B%20B%20%26%20C&limit=25", reads[^1].Uri.Query);
        Assert.All(reads, read => Assert.Equal(("5", "7"), (read.AsAccount, read.AsProfile)));
        Assert.Empty(_fixture.Silo.SentTo(HttpMethod.Get, Mine));
    }

    [Theory]
    [InlineData("  new title  ", "new%20title")]
    [InlineData("", null)]
    public async Task BackUsesTheLatestTextEvenWhenTheIssueWasOpenedDuringTheSearchDelay(string typed, string? encoded)
    {
        var page = _fixture.Admin();
        await page.OpenAsync();
        await page.SearchAsync("old", "audio");

        await page.ShowFromQueueAsync("i1", typed);
        Assert.True(page.HasDetail);
        Assert.Empty(page.Rows);
        Assert.Equal(2, _fixture.Silo.SentTo(HttpMethod.Get, Queue).Count);

        await page.BackCommand.ExecuteAsync(null);

        var request = _fixture.Silo.SentTo(HttpMethod.Get, Queue)[^1];
        string query = encoded is null ? "" : "&q=" + encoded;
        Assert.Equal("?status=open&category=audio" + query + "&limit=25", request.Uri.Query);
        Assert.False(page.HasDetail);
        Assert.Single(page.Rows);
    }

    [Fact]
    public async Task SwitchingOffViewerReporting_StillLetsAnActingAdminAnswerEarlierReports()
    {
        _fixture.Silo.On(HttpMethod.Get, Queue + "/counts", Ok("""{"enabled":false}"""));
        var page = _fixture.Admin();
        await page.OpenAsync();
        await page.ShowAsync("i1");
        Assert.True(page.ReportingOff);
        Assert.True(page.IsAvailable);
        Assert.Equal(2, page.Reports.Count);
    }

    [Theory]
    [InlineData(404)]
    [InlineData(403)]
    public async Task AnUnknownOrForbiddenAdminEndpoint_OffersNoQueueOrActions(int status)
    {
        _fixture.Silo.On(HttpMethod.Get, Queue + "/counts", ScriptedSilo.Problem(status, "unavailable"));
        var page = _fixture.Admin();
        await page.OpenMenuAsync();
        await page.ShowAsync("i1");
        Assert.False(page.IsAvailable);
        Assert.False(page.HasOpen);
        Assert.Empty(_fixture.Silo.SentTo(HttpMethod.Get, Queue));
        Assert.Empty(_fixture.Silo.SentTo(HttpMethod.Get, AdminDetail));
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(2, "r2")]
    public async Task AReply_GoesToAllOrOneReport_AndTheDetailIsReadAgain(int audienceIndex, string? reportId)
    {
        _fixture.Silo.On(HttpMethod.Post, AdminDetail + "/replies", Ok("""{"kind":"comment","body":"Try now."}"""));
        var page = _fixture.Admin();
        await page.OpenAsync();
        await page.ShowAsync("i1");
        Assert.Equal(["Lee", "Alex"], page.Reports.Select(r => r.Name));
        Assert.Contains("Granary", page.Reports[0].Playback.Select(f => f.Value));
        Assert.Contains("DE · SUBRIP · VTT", page.Reports[0].Playback.Select(f => f.Value));
        Assert.Contains("4", page.Reports[0].Observations.Select(f => f.Value));
        Assert.Contains("ended", page.Reports[0].PlaybackHeading, StringComparison.Ordinal);
        Assert.Equal("Volume", page.Thread.CategoryIcon);
        Assert.Contains("Only Alex", page.Thread.Activity[0].Byline, StringComparison.Ordinal);
        Assert.Contains("Sending to tracker", page.Thread.Activity[0].Byline, StringComparison.Ordinal);
        Assert.Equal("Only Alex", page.Audiences[2]);

        if (reportId is not null)
        {
            Assert.True(page.ChooseReporter(reportId));
        }
        Assert.Equal(audienceIndex, page.AudienceIndex);
        Assert.False(page.ChooseReporter("unknown"));
        page.Message = "  Try now.  ";
        await page.ReplyCommand.ExecuteAsync(null);

        var post = Assert.Single(_fixture.Silo.SentTo(HttpMethod.Post, AdminDetail + "/replies"));
        using var body = JsonDocument.Parse(post.Body!);
        Assert.Equal("Try now.", body.RootElement.GetProperty("body").GetString());
        Assert.Equal(reportId is not null, body.RootElement.TryGetProperty("report_id", out var recipient));
        if (reportId is not null)
        {
            Assert.Equal(reportId, recipient.GetString());
        }
        Assert.Equal(2, _fixture.Silo.SentTo(HttpMethod.Get, AdminDetail).Count);
        Assert.Empty(page.Message);
    }

    [Theory]
    [InlineData("resolved")]
    [InlineData("dismissed")]
    public async Task StatusChange_UsesTheDetailsETag_NoteAndServerResult(string status)
    {
        string closed = AdminRow.Replace("\"open\"", "\"" + status + "\"", StringComparison.Ordinal);
        _fixture.Silo.On(HttpMethod.Get, AdminDetail, Versioned(AdminRow), Versioned(closed, "v9"), Versioned(AdminRow, "v10"));
        _fixture.Silo.On(HttpMethod.Patch, AdminDetail, Ok(closed), Ok(AdminRow));
        var page = _fixture.Admin();
        await page.OpenAsync();
        await page.ShowAsync("i1");
        await page.ChangeStatusAsync(status, "   Corrected. ");
        Assert.True(page.CanReopen);
        Assert.False(page.CanClose);
        await page.ChangeStatusAsync("open", null);
        Assert.True(page.CanClose);
        var writes = _fixture.Silo.SentTo(HttpMethod.Patch, AdminDetail);
        Assert.Equal(["\"v7\"", "\"v9\""], writes.Select(w => w.IfMatch));
        Assert.All(writes, write => Assert.Equal(("5", "7"), (write.AsAccount, write.AsProfile)));
        using var body = JsonDocument.Parse(writes[0].Body!);
        Assert.Equal(status, body.RootElement.GetProperty("status").GetString());
        Assert.Equal("Corrected.", body.RootElement.GetProperty("note").GetString());
        Assert.Equal("""{"status":"open"}""", writes[1].Body);
    }

    [Fact]
    public async Task APreconditionFailure_Reloads_WithoutReplayingTheWrite()
    {
        _fixture.Silo.On(HttpMethod.Patch, AdminDetail, ScriptedSilo.Problem(412, "precondition_failed"));
        _fixture.Silo.On(HttpMethod.Get, AdminDetail, Versioned(AdminRow),
            Versioned(AdminRow.Replace("\"open\"", "\"dismissed\"", StringComparison.Ordinal), "v8"));
        var page = _fixture.Admin();
        await page.OpenAsync();
        await page.ShowAsync("i1");
        page.AudienceIndex = 2;
        page.Message = "private";
        await page.ChangeStatusAsync("resolved", null);

        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Patch, AdminDetail));
        Assert.Equal("dismissed", page.Thread.Status);
        Assert.Empty(page.Message);
        Assert.NotEmpty(page.Error);
    }

    [Fact]
    public async Task APrivateReply_NeverBecomesAPublicReplyWhenItsReporterWithdraws()
    {
        _fixture.Silo.On(HttpMethod.Get, AdminDetail, Versioned(AdminRow), Versioned(AdminRow.Replace("\"r2\"", "\"r3\"", StringComparison.Ordinal), "v8"));
        var page = _fixture.Admin();
        await page.OpenAsync();
        await page.ShowAsync("i1");
        Assert.Equal(new Uri("https://bugs.example/issues/8"), page.TrackerLink);
        page.AudienceIndex = 2;
        page.Message = "private";
        await page.RefreshCommand.ExecuteAsync(null);
        Assert.Empty(page.Message);
        Assert.False(page.ReplyCommand.CanExecute(null));
    }

    [Fact]
    public async Task MissingVersion_LeavesNoActionThatCanOverwriteAnotherAdmin()
    {
        _fixture.Silo.On(HttpMethod.Get, AdminDetail, Ok(AdminRow));
        var page = _fixture.Admin();
        await page.OpenAsync();
        await page.ShowAsync("i1");
        await page.ChangeStatusAsync("dismissed", null);
        await page.DeleteCommand.ExecuteAsync(null);
        Assert.NotEmpty(page.Error);
        Assert.DoesNotContain(_fixture.Silo.Sent, r => r.Method != HttpMethod.Get);
    }

    [Theory]
    [InlineData("failed", true)]
    [InlineData("unsupported", true)]
    [InlineData("pending", false)]
    [InlineData("sent", false)]
    [InlineData("detached", false)]
    public async Task Tracker_CanOnlyBeRetriedWhenRefused_AndNeverOpensAnUnsafeAddress(string state, bool retry)
    {
        string issue = AdminRow.Replace("\"failed\"", "\"" + state + "\"", StringComparison.Ordinal)
            .Replace("https://bugs.example/issues/8", "file:///C:/Users/foo", StringComparison.Ordinal);
        _fixture.Silo.On(HttpMethod.Get, AdminDetail, Versioned(issue));
        _fixture.Silo.On(HttpMethod.Post, AdminDetail + "/forward", ScriptedSilo.NoContent());
        var page = _fixture.Admin();
        await page.OpenAsync();
        await page.ShowAsync("i1");
        Assert.Equal(retry, page.CanForward);
        Assert.Null(page.TrackerLink);
        await page.ForwardCommand.ExecuteAsync(null);
        Assert.Equal(retry, _fixture.Silo.SentTo(HttpMethod.Post, AdminDetail + "/forward").Count > 0);
    }

    [Fact]
    public async Task ASharedTitleAndAReportReplyDoNotTurnIntoTheSameIdentifier()
    {
        var page = _fixture.Admin();
        await page.OpenAsync();
        await page.ShowAsync("i1");
        Assert.False(page.ChooseReporter("i1"));
        Assert.False(page.ChooseReporter("42"));
        Assert.True(page.ChooseReporter("r2"));
        await page.ChangeStatusAsync("resolved", new string('x', 2001));
        Assert.Empty(_fixture.Silo.SentTo(HttpMethod.Patch, AdminDetail));
        _fixture.Confirmation.Answer = true;
        _fixture.Confirmation.WhileAsking = () =>
        {
            _fixture.Session.ProfileId = "9";
            _fixture.Session.RaiseChanged();
            return Task.CompletedTask;
        };
        await page.DeleteCommand.ExecuteAsync(null);
        Assert.Empty(_fixture.Silo.SentTo(HttpMethod.Delete, AdminDetail));
        Assert.Empty(page.Reports);
    }

    [Fact]
    public async Task Delete_AsksFirst_AndUsesTheReadVersion()
    {
        _fixture.Silo.On(HttpMethod.Delete, AdminDetail, ScriptedSilo.NoContent());
        var page = _fixture.Admin();
        await page.OpenAsync();
        await page.ShowAsync("i1");
        _fixture.Confirmation.Answer = false;
        await page.DeleteCommand.ExecuteAsync(null);
        Assert.True(page.HasDetail);
        Assert.Empty(_fixture.Silo.SentTo(HttpMethod.Delete, AdminDetail));
        _fixture.Confirmation.Answer = true;
        await page.DeleteCommand.ExecuteAsync(null);
        Assert.Equal("\"v7\"", Assert.Single(_fixture.Silo.SentTo(HttpMethod.Delete, AdminDetail)).IfMatch);
        Assert.False(page.HasDetail);
    }

    [Theory]
    [InlineData("account")]
    [InlineData("server")]
    [InlineData("demoted")]
    [InlineData("credentials")]
    public async Task AChangedAdministrator_CannotReadOrWriteTheOldReports(string change)
    {
        var page = _fixture.Admin();
        await page.OpenAsync();
        await page.ShowAsync("i1");
        page.Message = "Do not send this.";
        switch (change)
        {
            case "account":
                _fixture.Session.Account = _fixture.Session.Account! with { Id = "9" };
                break;
            case "server":
                _fixture.Session.ActiveServer = ScriptedSilo.Entry("new", ScriptedSilo.Base);
                break;
            case "demoted":
                _fixture.Session.Account = _fixture.Session.Account! with { Role = "user" };
                break;
            case "credentials":
                _fixture.Silo.ActingAccount = () => "9";
                break;
        }
        _fixture.Session.RaiseChanged();
        await page.ReplyCommand.ExecuteAsync(null);
        await page.ChangeStatusAsync("resolved", null);

        Assert.DoesNotContain(_fixture.Silo.Sent, r => r.Method != HttpMethod.Get);
        Assert.False(page.HasDetail);
        Assert.Empty(page.Reports);
        Assert.Empty(page.Message);
    }
}
