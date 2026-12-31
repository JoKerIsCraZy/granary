using System.Net.Http.Headers;
using System.Text.Json;
using Granary.Core.Api;
using Granary.Core.Api.Admin;
using Granary.Core.IO;
using Granary.Core.ViewModels.Admin;
using Granary.Tests.Browse;
using Granary.Tests.Fakes;

namespace Granary.Tests.Admin;

public sealed class AdminDiagnosticsTests
{
    private const string Status = "api/v2/diagnostics/capabilities";
    private const string Reports = "api/v2/admin/diagnostics/reports";
    private const string Settings = "api/v2/admin/settings";
    private const string Single = Reports + "/12";
    private const string Uploads = Settings + "/diagnostics.uploads_enabled";
    private const string Page = """
        {"items":[{"id":"12","user_id":"3","short_id":"ABCDE","report_type":"native_crash","state":"ready","platform":"android-tv"}],
        "page":{"has_more":true,"next_cursor":"a+/ &"}}
        """;
    private const string Detail = """
        {"id":"12","short_id":"ABCDE","state":"ready","blob_bytes":4,"platform":"android","app_version":"1.1",
        "playback_session_ids":["one","two"],"manifest":{"device_summary":{"manufacturer":"Acme","model":"TV"},
        "report":{"os_version":"16"},"extension":{"enabled":true}}}
        """;
    private readonly BrowseFakeSilo _silo = new();
    private readonly FakeSessionManager _session = AdminUserPayloads.OwnerSession();

    public AdminDiagnosticsTests()
    {
        _silo.Map(Status, """{"status":"disabled","retention_days":7}""");
        _silo.Map(Settings + "/effective", _ =>
        {
            var response = BrowseFakeSilo.Json("""{"diagnostics.uploads_enabled":"false","other":"secret"}""");
            response.Headers.ETag = new EntityTagHeaderValue("\"s1\"");
            return response;
        });
        _silo.Map(Reports, Page);
        _silo.Map(Single, Detail);
    }

    private async Task<AdminDiagnosticsViewModel> OpenAsync()
    {
        var vm = new AdminDiagnosticsViewModel(_session, new ImmediateDispatcher(), new AdminDiagnosticsApi(_silo.Http));
        await vm.ActivateAsync();
        return vm;
    }

    [Fact]
    public async Task ExistingReportsStayVisibleWhenUploadsAreDisabled()
    {
        var vm = await OpenAsync();
        Assert.False(vm.UploadsEnabled);
        Assert.True(vm.CanToggle);
        Assert.Contains("7", vm.Retention, StringComparison.Ordinal);
        Assert.Equal("Android TV", Assert.Single(vm.Rows).Platform);
        Assert.Equal("25", Assert.Single(_silo.To(Reports)).Query("limit"));
        Assert.All(_silo.Requests, r => Assert.Equal(("1", "7"), (r.AsAccount, r.AsProfile)));
    }

    [Fact]
    public async Task PagesRememberTheAppliedFiltersAndAnOpaqueCursor()
    {
        var vm = await OpenAsync();
        await vm.ApplyAsync(new DiagnosticFilter(" 3 ", "android-tv", "native_crash", ShortId: " ID+1 "));
        await vm.NextAsync();
        var request = _silo.To(Reports).Last();
        Assert.Equal("3", request.Query("user_id"));
        Assert.Equal("android-tv", request.Query("platform"));
        Assert.Equal("native_crash", request.Query("report_type"));
        Assert.Equal("ID+1", request.Query("short_id"));
        Assert.Equal("a+/ &", request.Query("cursor"));
        Assert.False(vm.HasNext);
        await vm.PreviousAsync();
        Assert.Null(_silo.To(Reports).Last().Query("cursor"));
        Assert.False(vm.HasPrevious);
        await vm.ApplyAsync(new());
        Assert.Null(_silo.To(Reports).Last().Query("short_id"));
    }

    [Theory]
    [InlineData("01")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("9007199254740992")]
    public async Task InvalidUsersDoNotSilentlyRemoveTheFilter(string text)
    {
        var vm = await OpenAsync();
        await vm.ApplyAsync(new DiagnosticFilter(text));
        Assert.True(vm.IsError);
        Assert.Single(_silo.To(Reports));
    }

    [Fact]
    public async Task AConflictingSwitchChangeReloadsWithoutReplayingTheWrite()
    {
        _silo.Map(Uploads, request =>
        {
            Assert.Equal("\"s1\"", request.Headers.IfMatch.ToString());
            Assert.True(request.Options.TryGetValue(SiloRequestOptions.SingleAttempt, out bool once) && once);
            return BrowseFakeSilo.Problem(412, "stale");
        });
        var vm = await OpenAsync();
        await vm.SetUploadsAsync(true);
        var sent = Assert.Single(_silo.To(Uploads));
        Assert.Equal(HttpMethod.Put, sent.Method);
        Assert.Equal("""{"value":"true"}""", sent.Body);
        Assert.Equal(2, _silo.To(Status).Count);
        Assert.False(vm.UploadsEnabled);
        Assert.True(vm.IsError);
    }

    [Fact]
    public async Task DetailsRetainTheClientsOwnManifestAndCorrelatedSessions()
    {
        var vm = await OpenAsync();
        await vm.OpenAsync(vm.Rows[0]);
        var report = Assert.IsType<DiagnosticRow>(vm.Selected);
        Assert.Equal("Acme TV", report.Device);
        Assert.Equal("16", report.OperatingSystem);
        Assert.Equal(["one", "two"], report.PlaybackSessions);
        using var manifest = JsonDocument.Parse(report.Manifest);
        Assert.True(manifest.RootElement.GetProperty("extension").GetProperty("enabled").GetBoolean());
    }

    [Fact]
    public async Task AnAdministratorCannotDeleteFromAFormerVisit()
    {
        var vm = await OpenAsync();
        await vm.OpenAsync(vm.Rows[0]);
        var selected = vm.Selected!;
        vm.Deactivate();
        await vm.ActivateAsync();
        await vm.DeleteAsync(selected);
        Assert.Single(_silo.To(Single));
    }

    [Fact]
    public async Task DeleteRequiresTheCurrentlyDisplayedDetailAndRefreshesThePage()
    {
        var vm = await OpenAsync();
        await vm.OpenAsync(vm.Rows[0]);
        _silo.Map(Single, r =>
        {
            Assert.Equal(HttpMethod.Delete, r.Method);
            Assert.True(r.Options.TryGetValue(SiloRequestOptions.SingleAttempt, out bool once) && once);
            return BrowseFakeSilo.NoContent();
        });
        _silo.Map(Reports, """{"items":[]}""");
        await vm.DeleteAsync(vm.Selected!);
        Assert.Null(vm.Selected);
        Assert.Empty(vm.Rows);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CancellationAfterWritingABundleDiscardsOnlyTheTemporaryCopy(bool throwFromWriter)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            string path = Path.Combine(directory.FullName, "report.gz");
            File.WriteAllText(path, "existing");
            using var visit = new CancellationTokenSource();
            Assert.Throws<OperationCanceledException>(() => SafeFile.WriteWhole(path, temp =>
            {
                File.WriteAllText(temp, "private diagnostic report");
                visit.Cancel();
                if (throwFromWriter)
                {
                    visit.Token.ThrowIfCancellationRequested();
                }
            }, cancellationToken: visit.Token));
            Assert.Equal("existing", File.ReadAllText(path));
            Assert.Empty(directory.GetFiles("*.tmp"));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("text/html", 4)]
    [InlineData("application/gzip", 3)]
    public async Task APartialOrNonGzipAnswerCannotOverwriteAnExistingFile(string mime, int count)
    {
        _silo.Map(Single + "/download", _ =>
        {
            // A valid signature lets each case isolate the other check, MIME type or advertised size.
            byte[] signature = [0x1f, 0x8b, 0x08, 0x00];
            var response = new HttpResponseMessage { Content = new ByteArrayContent(signature, 0, count) };
            response.Content.Headers.ContentType = new MediaTypeHeaderValue(mime);
            return response;
        });
        var vm = await OpenAsync();
        await vm.OpenAsync(vm.Rows[0]);
        string target = Path.GetTempFileName();
        try
        {
            await File.WriteAllTextAsync(target, "before", TestContext.Current.CancellationToken);
            await vm.SaveBundleAsync(vm.Selected!, target);
            Assert.True(vm.IsError);
            Assert.Equal("before", await File.ReadAllTextAsync(target, TestContext.Current.CancellationToken));
        }
        finally
        {
            File.Delete(target);
        }
    }

    [Fact]
    public async Task AFailedSwitchWriteReloadsTheActualVersionBeforeAnotherTry()
    {
        _silo.Map(Uploads, _ => BrowseFakeSilo.Problem(503, "unavailable"));
        var vm = await OpenAsync();
        await vm.SetUploadsAsync(true);
        Assert.True(vm.IsError);
        Assert.False(vm.UploadsEnabled);
        Assert.True(vm.CanToggle);
        Assert.Equal(2, _silo.To(Settings + "/effective").Count);
        Assert.Single(_silo.To(Uploads));
    }

    [Fact]
    public async Task AValidBundleAfterAFailedOneClearsThePreviousError()
    {
        byte[] bytes = [0x1f, 0x8b, 0x08, 0x00];
        _silo.Map(Single + "/download", _ => BrowseFakeSilo.Problem(503, "busy"));
        var vm = await OpenAsync();
        await vm.OpenAsync(vm.Rows[0]);
        string file = Path.GetTempFileName();
        try
        {
            await vm.SaveBundleAsync(vm.Selected!, file);
            Assert.True(vm.IsError);
            _silo.Map(Single + "/download", _ =>
            {
                var response = new HttpResponseMessage { Content = new ByteArrayContent(bytes) };
                response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/gzip");
                return response;
            });
            await vm.SaveBundleAsync(vm.Selected!, file);
            Assert.False(vm.IsError);
            Assert.False(vm.HasMessage);
            Assert.Equal(bytes, await File.ReadAllBytesAsync(file, TestContext.Current.CancellationToken));
        }
        finally
        {
            File.Delete(file);
        }
    }
}
