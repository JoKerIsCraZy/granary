using System.Net;
using Granary.Core.LiveTv;
using Granary.Core.ViewModels.Settings;
using Granary.Tests.LiveTv;
using Granary.Tests.Profiles;

namespace Granary.Tests.Settings;

/// <summary>Settings → Playback → Live: the buffer live channels start with, and the channels' logos over the picture.</summary>
public sealed class LiveTvSettingsViewModelTests : IDisposable
{
    private readonly LiveTvHarness _tv = new();
    private readonly LiveTvScreenLogos _logos;

    public LiveTvSettingsViewModelTests()
    {
        _logos = new LiveTvScreenLogos(_tv.Settings, _tv.Library.Logs.For<LiveTvScreenLogos>());
        Offer("""["scheduled", "live"]""", "5");
        _tv.Settings.Set(LiveTvSettingsViewModel.BufferKey, "0", "default");
        _tv.Settings.Set(LiveTvScreenLogos.Key, "true", "default");
    }

    public void Dispose() => _tv.Dispose();

    [Fact]
    public async Task TheServersBuffer_IsNamed_AndAnotherOneIsTheProfiles()
    {
        var page = await OpenAsync();
        Assert.Equal((true, true, true), (page.IsShown, page.ShowsBuffer, page.ShowsLogos));
        Assert.Equal(["Server default (5 seconds extra)", "Automatic", "5 seconds extra", "10 seconds extra"], page.BufferChoices.Select(c => c.Label));
        Assert.Equal("server", page.SelectedBuffer?.Value);
        Assert.Empty(_tv.Settings.Writes);

        page.SelectedBuffer = page.BufferChoices[3];
        page.SelectedBuffer = page.BufferChoices[0];
        Assert.Equal(["save tv.live_buffer_seconds 10", "reset tv.live_buffer_seconds"], _tv.Settings.Writes);
    }

    [Fact]
    public async Task AnAmountAnotherClientStored_ReadsAsItself_AndAChoiceClearsTheDevicesOwn()
    {
        _tv.Settings.Set(LiveTvSettingsViewModel.BufferKey, "7", "profile_device");
        var page = await OpenAsync();
        Assert.Equal(("7 seconds extra", 5), (page.SelectedBuffer?.Label, page.BufferChoices.Count));

        page.SelectedBuffer = page.BufferChoices[1];
        page.SelectedBuffer = page.BufferChoices[2];
        Assert.Equal(["save tv.live_buffer_seconds 0 clearing the device", "save tv.live_buffer_seconds 5"], _tv.Settings.Writes);
    }

    [Fact]
    public async Task TheLogos_FollowTheSwitchAtOnce()
    {
        await _logos.RefreshAsync(TestContext.Current.CancellationToken);
        var page = await OpenAsync();
        Assert.True(page.ShowsScreenLogos);

        page.ShowsScreenLogos = false;
        Assert.Equal(["save tv.on_screen_logos false"], _tv.Settings.Writes);
        Assert.False(_logos.AreShown);
    }

    [Fact]
    public async Task ARefusedSave_PutsTheControlBack_AndSaysSo()
    {
        await _logos.RefreshAsync(TestContext.Current.CancellationToken);
        var page = await OpenAsync();
        _tv.Settings.Refuses = true;

        page.SelectedBuffer = page.BufferChoices[2];
        Assert.Equal(("server", "Failed to save playback setting"), (page.SelectedBuffer?.Value, page.ErrorMessage));
        page.ShowsScreenLogos = false;
        Assert.Equal((true, true), (page.ShowsScreenLogos, _logos.AreShown));

        _tv.Settings.Refuses = false;
        page.SelectedBuffer = page.BufferChoices[2];
        Assert.Equal(("5", ""), (page.SelectedBuffer?.Value, page.ErrorMessage));
    }

    [Fact]
    public async Task ARefusedSave_LeavesAChoiceMadeSince_AlsoTheSameOne()
    {
        var page = await OpenAsync();
        var first = new TaskCompletionSource();
        var others = new TaskCompletionSource();
        _tv.Settings.Gate = first;
        page.SelectedBuffer = page.BufferChoices[2];
        page.SelectedBuffer = page.BufferChoices[3];
        page.SelectedBuffer = page.BufferChoices[2];
        page.ShowsScreenLogos = false;
        page.ShowsScreenLogos = true;
        page.ShowsScreenLogos = false;

        _tv.Settings.Gate = others;
        _tv.Settings.Refuses = true;
        first.SetResult();
        Assert.Equal(("5", "Failed to save playback setting"), (page.SelectedBuffer?.Value, page.ErrorMessage));

        _tv.Settings.Refuses = false;
        others.SetResult();
        Assert.Equal(("5", false), (page.SelectedBuffer?.Value, page.ShowsScreenLogos));
        Assert.Equal(6, _tv.Settings.Writes.Count);
    }

    [Fact]
    public async Task ARefusedLogoSave_LeavesTheSwitchAsChosenSince()
    {
        var page = await OpenAsync();
        var first = new TaskCompletionSource();
        var others = new TaskCompletionSource();
        _tv.Settings.Gate = first;
        page.ShowsScreenLogos = false;
        page.ShowsScreenLogos = true;
        page.ShowsScreenLogos = false;

        _tv.Settings.Gate = others;
        _tv.Settings.Refuses = true;
        first.SetResult();
        Assert.Equal((false, "Failed to save playback setting"), (page.ShowsScreenLogos, page.ErrorMessage));

        _tv.Settings.Refuses = false;
        others.SetResult();
        Assert.False(page.ShowsScreenLogos);
        Assert.Equal(["save tv.on_screen_logos false", "save tv.on_screen_logos true", "save tv.on_screen_logos false"], _tv.Settings.Writes);
    }

    [Theory]
    [InlineData("""["scheduled"]""", "5", true)]
    [InlineData("""["scheduled", "live"]""", "null", true)]
    [InlineData("""["scheduled"]""", "5", false)]
    public async Task WhatTheServerOrTheProfileLacks_IsNotOffered(string modes, string buffer, bool knowsLogos)
    {
        Offer(modes, buffer);
        if (!knowsLogos)
        {
            _tv.Settings.Values.Remove(LiveTvScreenLogos.Key);
        }
        var page = await OpenAsync();
        Assert.Equal((knowsLogos, false, knowsLogos), (page.IsShown, page.ShowsBuffer, page.ShowsLogos));
    }

    [Fact]
    public async Task WithoutLiveTv_NothingIsShown()
    {
        _tv.Library.Answer(LiveTvHarness.Capabilities, ScriptedSilo.Problem(404, "not_found"));
        Assert.False((await OpenAsync()).IsShown);
    }

    private void Offer(string modes, string buffer) => _tv.Library.Answer(LiveTvHarness.Capabilities, ScriptedSilo.Json(HttpStatusCode.OK,
        $$"""{ "state": "available", "allowed": true, "supported_modes": {{modes}}, "live_buffer_default_seconds": {{buffer}} }"""));

    private async Task<LiveTvSettingsViewModel> OpenAsync()
    {
        var page = new LiveTvSettingsViewModel(_tv.Settings, _tv.Feature, _logos, _tv.Library.Logs.For<LiveTvSettingsViewModel>());
        await page.LoadAsync(TestContext.Current.CancellationToken);
        return page;
    }
}
