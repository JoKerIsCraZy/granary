using System.Net;
using System.Text.Json;
using Granary.Core.Api;
using Granary.Tests.Browse;

namespace Granary.Tests.Reader;

public sealed partial class ReaderTests
{
    [Fact]
    public async Task ConfigChangesUseTheLastAcknowledgedValidatorAndKeepOtherKeys()
    {
        int version = 1;
        _server.Map(Config, request =>
        {
            if (request.Method == HttpMethod.Put)
            {
                Assert.True(request.IsSingleAttempt());
                Assert.Equal($"\"v{version}\"", Assert.Single(request.Headers.IfMatch).Tag);
                version++;
            }
            return Versioned(Defaults, $"v{version}");
        });
        var vm = await OpenAsync();
        vm.ChangeSettings(vm.Settings with { FontSize = 110 });
        await vm.FlushAsync();
        vm.ChangeSettings(vm.Settings with { FontSize = 144 });
        await vm.CloseAsync();
        Assert.Equal(3, version);
        using var body = JsonDocument.Parse(_server.To(Config)[^1].Body!);
        var config = body.RootElement.GetProperty("config");
        Assert.Equal(5, config.GetProperty("other").GetInt32());
        Assert.Equal(144, config.GetProperty("settings").GetProperty("fontSize").GetInt32());
    }

    [Fact]
    public async Task AStaleReaderConfigurationCannotOverwriteAnotherClientsSettings()
    {
        _server.Map(Config, request => request.Method == HttpMethod.Get
            ? Versioned(Defaults, "config")
            : BrowseFakeSilo.Problem(412, "stale"));
        var vm = await OpenAsync();
        vm.ChangeSettings(vm.Settings with { Theme = "dark" });
        await vm.FlushAsync();
        Assert.NotEmpty(vm.Warning);
        Assert.True(vm.Ready);
        vm.ChangeSettings(vm.Settings with { Theme = "light" });
        await vm.CloseAsync();
        Assert.Single(_server.To(Config), r => r.Method == HttpMethod.Put);
    }

    [Fact]
    public async Task FailureToRestoreNeverWritesAnUnintendedPosition()
    {
        _server.Map(Progress, _ => BrowseFakeSilo.Problem(503, "unavailable"));
        var vm = await OpenAsync();
        Assert.NotEmpty(vm.Warning);
        vm.Move(.08);
        await vm.CloseAsync();
        Assert.Single(_server.To(Progress));
    }

    [Fact]
    public async Task AnnotationsFollowCursorsDeduplicateAndUseTheDisplayedVersionForDeletion()
    {
        _server.Map(Notes, request => BrowseFakeSilo.Json(request.RequestUri!.Query.Contains("cursor=", StringComparison.Ordinal)
            ? """{"items":[""" + Mark + """],"page":{"has_more":false}}"""
            : """{"items":[""" + Mark + """],"page":{"has_more":true,"next_cursor":"a+b="}}"""));
        _server.Map(Notes + "/a123", request =>
        {
            Assert.True(request.IsSingleAttempt());
            Assert.Equal(HttpMethod.Delete, request.Method);
            Assert.Equal("\"mark\"", Assert.Single(request.Headers.IfMatch).Tag);
            return BrowseFakeSilo.NoContent();
        });
        var vm = await OpenAsync();
        Assert.Equal("a+b=", _server.To(Notes)[1].Query("cursor"));
        Assert.Equal("50", _server.To(Notes)[0].Query("limit"));
        var note = Assert.Single(vm.Notes);
        Assert.True(await vm.DeleteAsync(note));
        Assert.Empty(vm.Notes);
        await vm.CloseAsync();
    }

    [Fact]
    public async Task ARepeatedCursorDoesNotKeepTheReaderLoading()
    {
        _server.Map(Notes, """{"items":[],"page":{"has_more":true,"next_cursor":"loop"}}""");
        var vm = await OpenAsync();
        Assert.Equal(2, _server.To(Notes).Count);
        Assert.NotEmpty(vm.Warning);
        await vm.CloseAsync();
    }

    [Fact]
    public async Task ABookmarkGetsAClientIdAndAnEditOnlySendsTheNote()
    {
        _server.Map(Notes, async (request, token) =>
        {
            if (request.Method == HttpMethod.Get)
            {
                return BrowseFakeSilo.Json("""{"items":[]}""");
            }
            Assert.True(request.IsSingleAttempt());
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            string id = body.RootElement.GetProperty("id").GetString()!;
            Assert.True(Guid.TryParse(id, out _));
            Assert.Equal("bookmark", body.RootElement.GetProperty("kind").GetString());
            Assert.Equal("fraction:0.25", body.RootElement.GetProperty("location").GetString());
            _server.Map(Notes + "/" + id, edit =>
            {
                Assert.Equal(HttpMethod.Patch, edit.Method);
                Assert.Equal("\"mark\"", Assert.Single(edit.Headers.IfMatch).Tag);
                return BrowseFakeSilo.Json(Mark.Replace("a123", id, StringComparison.Ordinal)
                    .Replace("Bookmark", "Revised", StringComparison.Ordinal));
            });
            return BrowseFakeSilo.Json(Mark.Replace("a123", id, StringComparison.Ordinal), HttpStatusCode.Created);
        });
        var vm = await OpenAsync();
        vm.Move(.25);
        Assert.True(await vm.BookmarkAsync());
        var note = Assert.Single(vm.Notes);
        Assert.True(await vm.EditAsync(note, "Revised"));
        Assert.Equal("Revised", Assert.Single(vm.Notes).Note);
        using var patch = JsonDocument.Parse(Assert.Single(_server.To(Notes + "/" + note.Id)).Body!);
        Assert.Equal("note", Assert.Single(patch.RootElement.EnumerateObject()).Name);
        await vm.CloseAsync();
    }

    [Fact]
    public async Task ALostBookmarkReplyRetainsItsIdAcrossOtherBookmarksUntilAcknowledged()
    {
        var ids = new List<string>();
        _server.Map(Notes, async (request, token) =>
        {
            if (request.Method == HttpMethod.Get)
            {
                return BrowseFakeSilo.Json("""{"items":[]}""");
            }
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            var id = body.RootElement.GetProperty("id").GetString()!;
            ids.Add(id);
            if (ids.Count == 1)
            {
                throw new HttpRequestException();
            }
            return BrowseFakeSilo.Json(Mark.Replace("a123", id, StringComparison.Ordinal));
        });
        var vm = await OpenAsync();
        Assert.False(await vm.BookmarkAsync(.25));
        Assert.True(await vm.BookmarkAsync(.5));
        Assert.True(await vm.BookmarkAsync(.25));
        Assert.True(await vm.BookmarkAsync(.25));
        Assert.Equal(ids[0], ids[2]);
        Assert.NotEqual(ids[0], ids[1]);
        Assert.NotEqual(ids[0], ids[3]);
        await vm.CloseAsync();
    }

    [Fact]
    public async Task APageBookmarkTargetsTheDisplayedPageInsteadOfTheFollowingPage()
    {
        _server.Map(Notes, async (req, token) =>
        {
            if (req.Method == HttpMethod.Get)
            {
                return BrowseFakeSilo.Json("""{"items":[]}""");
            }
            using var body = JsonDocument.Parse(await req.Content!.ReadAsStringAsync(token));
            string id = body.RootElement.GetProperty("id").GetString()!;
            Assert.Equal("fraction:0.25", body.RootElement.GetProperty("location").GetString());
            return BrowseFakeSilo.Json(Mark.Replace("a123", id, StringComparison.Ordinal));
        });
        var vm = await OpenAsync();
        vm.Move(.5, page: 2);
        Assert.True(await vm.BookmarkAsync(.25));
        await vm.CloseAsync();
    }

    [Fact]
    public async Task AForbiddenDeleteDropsPrivatePagesInsteadOfShowingPreviousProfileData()
    {
        _server.Map(Notes, """{"items":[""" + Mark + "]}").Map(Notes + "/a123", _ => BrowseFakeSilo.Problem(403, "denied"));
        var vm = await OpenAsync();
        Assert.False(await vm.DeleteAsync(Assert.Single(vm.Notes)));
        Assert.False(vm.Ready);
        Assert.Empty(vm.Notes);
        Assert.Null(vm.Book);
        await vm.CloseAsync();
    }
}
