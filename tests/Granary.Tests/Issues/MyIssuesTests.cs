using System.Text.Json;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.ViewModels.Issues;
using Granary.Tests.Profiles;
using static Granary.Tests.Issues.IssueQueueFixture;

namespace Granary.Tests.Issues;

public sealed class MyIssuesTests
{
    private readonly IssueQueueFixture _fixture = new();

    [Fact]
    public async Task Mine_PagesWithAnOpaqueCursor_AndAFilterStartsAtTheBeginning()
    {
        var silo = _fixture.Silo;
        silo.On(HttpMethod.Get, Mine,
            Ok(List(ViewerRow).Replace("\"has_more\":false", "\"has_more\":true,\"next_cursor\":\"a/b?\"", StringComparison.Ordinal)),
            Ok(List(ViewerRow.Replace("\"r1\"", "\"r2\"", StringComparison.Ordinal))), Ok(List("")));
        var page = _fixture.Viewer();
        await page.OpenAsync();
        Assert.Equal("Moon", Assert.Single(page.Rows).Title);
        Assert.StartsWith("S02E03 · Phases · Audio", page.Rows[0].Subtitle, StringComparison.Ordinal);
        Assert.True(page.CanLoadMore);

        await page.LoadMoreCommand.ExecuteAsync(null);
        Assert.Equal(["r1", "r2"], page.Rows.Select(r => r.Id));
        Assert.False(page.CanLoadMore);
        await page.FilterAsync("resolved");

        Assert.Empty(page.Rows);
        Assert.True(page.IsEmpty);
        var reads = silo.SentTo(HttpMethod.Get, Mine);
        Assert.Equal(["?limit=25", "?cursor=a%2Fb%3F&limit=25", "?status=resolved&limit=25"], reads.Select(r => r.Uri.Query));
        Assert.All(reads, read => Assert.Equal(("5", "7"), (read.AsAccount, read.AsProfile)));
        Assert.DoesNotContain(silo.Sent, r => r.Uri.AbsolutePath.Contains("admin", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AComment_UsesTheReportIdAndTheDisclosureFromThatReport(bool shared)
    {
        var silo = _fixture.Silo;
        if (!shared)
        {
            silo.On(HttpMethod.Get, Reports, Ok(ViewerRow.Replace("\"comments_shared_with_tracker\":true",
                "\"comments_shared_with_tracker\":false", StringComparison.Ordinal)));
        }
        silo.On(HttpMethod.Post, Reports + "/comments", Ok("""{"kind":"comment","body":"Better."}"""));
        var page = _fixture.Viewer();
        await page.OpenAsync("r1");

        Assert.True(page.HasDetail);
        Assert.True(page.CanComment);
        Assert.Equal(shared, page.ShowsTrackerNotice);
        Assert.Contains("12:34", page.Thread.Facts.Select(f => f.Value));
        Assert.Equal("Try now.", Assert.Single(page.Thread.Activity).Body);
        Assert.Empty(page.Thread.CategoryIcon);
        page.OpenTitleCommand.Execute(null);
        Assert.Equal((AppRoute.Item, "42"), Assert.Single(_fixture.Navigation.Navigations));
        page.Message = new string('x', 2001);
        Assert.False(page.CommentCommand.CanExecute(null));
        page.Message = "  Better.  ";
        await page.CommentCommand.ExecuteAsync(null);

        var post = Assert.Single(silo.SentTo(HttpMethod.Post, Reports + "/comments"));
        Assert.Equal(("5", "7"), (post.AsAccount, post.AsProfile));
        using var body = JsonDocument.Parse(post.Body!);
        Assert.Equal("Better.", body.RootElement.GetProperty("body").GetString());
        Assert.Equal(shared, body.RootElement.TryGetProperty("tracker_disclosure_shown", out var shown));
        if (shared)
        {
            Assert.True(shown.GetBoolean());
        }
        Assert.Empty(page.Message);
        Assert.Equal(2, silo.SentTo(HttpMethod.Get, Reports).Count);
    }

    [Fact]
    public async Task AReceipt_HidesOldPrivateFields_EvenIfTheServerLeftThemIn_AndCanOnlyBeWithdrawn()
    {
        string receipt = ViewerRow.Replace("\"status\"", "\"receipt\":true,\"status\"", StringComparison.Ordinal);
        _fixture.Silo.On(HttpMethod.Get, Mine, Ok(List(receipt)), Ok(List("")));
        _fixture.Silo.On(HttpMethod.Get, Reports, Ok(receipt));
        _fixture.Silo.On(HttpMethod.Delete, Reports, ScriptedSilo.NoContent());
        var page = _fixture.Viewer();
        await page.OpenAsync();
        Assert.Equal("A title you can no longer open", Assert.Single(page.Rows).Title);
        await page.ShowAsync("r1");

        Assert.True(page.Thread.Receipt);
        Assert.False(page.CanComment || page.CanFix || page.CanReopen || page.Thread.HasTitleLink || page.ShowsTrackerNotice);
        Assert.Empty(page.Thread.Activity);
        Assert.Empty(page.Thread.Description);
        Assert.DoesNotContain(page.Thread.Facts, f => f.Value is "2160p" or "12:34");
        page.Message = "No";
        await page.CommentCommand.ExecuteAsync(null);
        await page.FixCommand.ExecuteAsync(null);
        await page.ReopenCommand.ExecuteAsync(null);
        Assert.DoesNotContain(_fixture.Silo.Sent, r => r.Method == HttpMethod.Post);

        _fixture.Confirmation.Answer = false;
        await page.WithdrawCommand.ExecuteAsync(null);
        Assert.Empty(_fixture.Silo.SentTo(HttpMethod.Delete, Reports));
        _fixture.Confirmation.Answer = true;
        await page.WithdrawCommand.ExecuteAsync(null);
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Delete, Reports));
        Assert.False(page.HasDetail);
        Assert.True(page.IsEmpty);
    }

    [Fact]
    public async Task FixedForMe_UsesTheStatusTheServerReturned_AndReopenExplainsAConflict()
    {
        string closed = ViewerRow.Replace("\"open\"", "\"resolved\"", StringComparison.Ordinal);
        _fixture.Silo.On(HttpMethod.Post, Reports + "/resolve", Ok(ViewerRow), Ok(closed));
        _fixture.Silo.On(HttpMethod.Post, Reports + "/reopen", ScriptedSilo.Problem(409, "conflict"), Ok(ViewerRow));
        var page = _fixture.Viewer();
        await page.OpenAsync("r1");

        await page.FixCommand.ExecuteAsync(null);
        Assert.True(page.CanFix);
        Assert.False(page.CanReopen);
        Assert.Equal("Thanks. We let the admins know.", page.Notice);
        await page.FixCommand.ExecuteAsync(null);
        Assert.True(page.CanReopen);
        Assert.False(page.CanFix);
        await page.ReopenCommand.ExecuteAsync(null);
        Assert.Equal("Another open issue already covers this.", page.Error);
        await page.ReopenCommand.ExecuteAsync(null);
        Assert.True(page.CanFix);
        Assert.Empty(page.Error);
    }

    [Fact]
    public async Task CommentsUnavailable_HidesTheComposer()
    {
        _fixture.Silo.On(HttpMethod.Get, Mine + "/status", Ok("""{"state":"available","allowed":true}"""));
        var page = _fixture.Viewer();
        await page.OpenAsync("r1");
        Assert.False(page.CanComment);
        Assert.False(page.ShowsTrackerNotice);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(404)]
    [InlineData(409)]
    public async Task DisabledOrForbidden_ShowsNoReports_EvenOnDirectNavigation(int failure)
    {
        _fixture.Silo.On(HttpMethod.Get, Mine + "/status", failure == 0 ? Ok("""{"state":"available","allowed":false}""")
            : ScriptedSilo.Problem(failure, failure == 409 ? ProblemCodes.CapabilityDisabled : ProblemCodes.NotFound));
        var page = _fixture.Viewer();
        await page.OpenAsync("r1");
        Assert.False(page.IsAvailable);
        Assert.Empty(page.Rows);
        Assert.Single(_fixture.Silo.Sent);
    }

    [Fact]
    public async Task AnOldReadOrConfirmation_CannotCrossProfiles()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _fixture.Silo.On(HttpMethod.Get, Reports, async () => { await gate.Task; return await Ok(ViewerRow)(); });
        var page = _fixture.Viewer();
        var loading = page.OpenAsync("r1");
        _fixture.Session.ProfileId = "8";
        _fixture.Session.RaiseChanged();
        gate.SetResult();
        await loading;
        Assert.False(page.HasDetail);
        Assert.Empty(page.Thread.Activity);

        await page.OpenAsync("r1");
        _fixture.Confirmation.WhileAsking = () =>
        {
            _fixture.Session.Account = _fixture.Session.Account! with { Id = "6" };
            _fixture.Session.RaiseChanged();
            return Task.CompletedTask;
        };
        await page.WithdrawCommand.ExecuteAsync(null);
        Assert.Empty(_fixture.Silo.SentTo(HttpMethod.Delete, Reports));
        Assert.False(page.HasDetail);
    }

    [Fact]
    public async Task AnEarlierPageCannotOverwriteANewerStatus_EvenWhenItIgnoresCancellation()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _fixture.Silo.On(HttpMethod.Get, Mine, Ok(List(ViewerRow)), async () => { await gate.Task; return await Ok(List(ViewerRow))(); }, Ok(List("")));
        var page = _fixture.Viewer();
        await page.OpenAsync();
        var first = page.FilterAsync("open");
        Assert.True(page.IsBusy);
        await page.FilterAsync("dismissed");
        gate.SetResult();
        await first;

        Assert.True(page.IsEmpty);
        Assert.Equal("dismissed", page.Filter);
        Assert.False(page.HasError);
        Assert.Empty(page.Rows);
    }

    [Fact]
    public async Task OnlyOneCopyOfACommentIsSubmitted_AndClosingCannotShowALateAnswer()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _fixture.Silo.On(HttpMethod.Post, Reports + "/comments", async () =>
        {
            await gate.Task;
            return await Ok("""{"kind":"comment","body":"Try now."}""")();
        });
        var page = _fixture.Viewer();
        await page.OpenAsync("r1");
        page.Message = "Try now.";
        var first = page.CommentCommand.ExecuteAsync(null);
        await page.CommentCommand.ExecuteAsync(null);
        await page.BackCommand.ExecuteAsync(null);
        Assert.True(page.HasDetail);
        page.Close();
        gate.SetResult();
        await first;
        Assert.Empty(page.Message);
        Assert.False(page.HasDetail);
        Assert.Empty(page.Error);
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Post, Reports + "/comments"));
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Get, Reports));
    }

    [Fact]
    public async Task DisabledDuringAComment_HidesAllDetailsAndActions()
    {
        _fixture.Silo.On(HttpMethod.Post, Reports + "/comments", ScriptedSilo.Problem(409, ProblemCodes.CapabilityDisabled));
        var page = _fixture.Viewer();
        await page.OpenAsync("r1");
        Assert.True(_fixture.Reporting.Status?.CanReport);
        page.Message = "Private words";
        await page.CommentCommand.ExecuteAsync(null);
        Assert.Null(_fixture.Reporting.Status);
        Assert.False(page.CanComment);
        Assert.False(page.IsAvailable);
        Assert.False(page.HasDetail);
        Assert.NotEmpty(page.Error);
        Assert.Empty(page.Message);
        Assert.Empty(page.Rows);
        Assert.True((await _fixture.Reporting.GetAsync(TestContext.Current.CancellationToken))?.CanReport);
        Assert.Equal(2, _fixture.Silo.SentTo(HttpMethod.Get, Mine + "/status").Count);
    }

    [Fact]
    public async Task RepeatedCursorsAndRows_DoNotLoop()
    {
        _fixture.Silo.On(HttpMethod.Get, Mine,
            Ok(List(ViewerRow).Replace("\"has_more\":false", "\"has_more\":true,\"next_cursor\":\"next\"", StringComparison.Ordinal)));
        var page = _fixture.Viewer();
        await page.OpenAsync();
        await page.LoadMoreCommand.ExecuteAsync(null);
        await page.LoadMoreCommand.ExecuteAsync(null);
        Assert.Single(page.Rows);
        Assert.False(page.CanLoadMore);
        Assert.Equal(2, _fixture.Silo.SentTo(HttpMethod.Get, Mine).Count);
    }

    [Fact]
    public async Task AFailedComment_KeepsTheDraft_AndAStaleCommandCannotSendItAfterLeaving()
    {
        _fixture.Silo.On(HttpMethod.Post, Reports + "/comments", ScriptedSilo.NetworkError());
        MyIssuesViewModel page = _fixture.Viewer();
        await page.OpenAsync("r1");
        page.Message = "My private note";
        await page.CommentCommand.ExecuteAsync(null);
        Assert.NotEmpty(page.Error);
        Assert.Equal("My private note", page.Message);
        Assert.DoesNotContain(_fixture.Logs.Lines, s => s.Contains("private", StringComparison.Ordinal));

        page.Close();
        await page.CommentCommand.ExecuteAsync(null);
        Assert.Empty(page.Message);
        Assert.Empty(page.Rows);
        Assert.False(page.HasDetail);
        Assert.Single(_fixture.Silo.SentTo(HttpMethod.Post, Reports + "/comments"));
    }
}
