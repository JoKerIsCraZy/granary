using System.Net;
using Granary.Core.Api.Settings;
using Granary.Core.Overlays;
using Granary.Core.ViewModels.Settings;
using Granary.Tests.Browse;
using Granary.Tests.Fakes;
using Granary.Tests.Profiles;
using Xunit;

namespace Granary.Tests.Overlays;

/// <summary>Whether posters count the episodes of shows not started: read per profile, saved at once, and its settings row.</summary>
public sealed class UnstartedCountSettingTests
{
    private const string EffectivePath = "api/v2/settings/values/effective";
    private const string ValuePath = "api/v2/settings/values/ui.card_unstarted_episode_counts";
    private const string Description = "Show how many episodes a series or season has on its poster before you start watching it.";

    private readonly LibraryHarness _harness = new();

    public UnstartedCountSettingTests()
    {
        _harness.Answer(EffectivePath, Answer("false"));
        _harness.Silo.On(HttpMethod.Put, ValuePath, ScriptedSilo.NoContent());
    }

    private static string Answer(string value) =>
        $$"""{ "items": [ { "key": "ui.card_unstarted_episode_counts", "source": "profile", "value": {{value}} } ], "revision": 34 }""";

    private UnstartedCountSetting Create() =>
        new(_harness.Session, new SettingsApi(_harness.Silo.Http), new ImmediateDispatcher(), _harness.Logs.For<UnstartedCountSetting>());

    private BadgeSettingsViewModel Page(UnstartedCountSetting setting) =>
        new(new CardOverlaySettings(_harness.Session, new SettingsApi(_harness.Silo.Http), new(_harness.Silo.Http), new ImmediateDispatcher(),
            _harness.Logs.For<CardOverlaySettings>()), setting);

    private List<string?> Saved => [.. _harness.Silo.SentTo(HttpMethod.Put, ValuePath).Select(r => r.Body)];

    [Fact]
    public async Task TheProfilesChoice_IsReadOnItsOwn_AndApplies()
    {
        _harness.Answer(EffectivePath, Answer("true"));
        var setting = Create();
        Assert.False(setting.IsOn);

        await setting.StartAsync();

        Assert.True(setting.IsOn);
        Assert.Equal("keys=ui.card_unstarted_episode_counts", Assert.Single(_harness.Queries(EffectivePath)));
    }

    [Fact]
    public async Task AChange_AppliesAtOnce_AndIsSavedForTheProfile()
    {
        var setting = Create();
        await setting.StartAsync();

        var save = setting.SetAsync(true);
        Assert.True(setting.IsOn);
        await save;

        Assert.Equal(["{\"value\":true}"], Saved);
        Assert.Contains("scope=profile", _harness.Silo.SentTo(HttpMethod.Put, ValuePath)[0].Uri.Query, StringComparison.Ordinal);
        Assert.False(setting.SaveFailed);
    }

    [Fact]
    public async Task ARefusedChange_GoesBack_AndTheRowSaysSo()
    {
        _harness.Silo.On(HttpMethod.Put, ValuePath, ScriptedSilo.Problem(500, "internal"));
        var setting = Create();
        await setting.StartAsync();
        using var page = Page(setting);

        page.CountsUnstarted = true;
        await setting.Working;

        Assert.False(page.CountsUnstarted);
        Assert.Equal("Couldn't save this setting", page.UnstartedCountsDescription);

        _harness.Silo.On(HttpMethod.Put, ValuePath, ScriptedSilo.NoContent());
        page.CountsUnstarted = true;
        await setting.Working;
        Assert.True(page.CountsUnstarted);
        Assert.Equal(Description, page.UnstartedCountsDescription);
    }

    [Fact]
    public async Task AnOlderServer_HasNoRow()
    {
        _harness.Silo.On(HttpMethod.Get, EffectivePath, ScriptedSilo.Problem(422, "validation_failed"));
        var setting = Create();
        using var page = Page(setting);

        await setting.StartAsync();

        Assert.False(setting.IsOn);
        Assert.False(page.ShowsUnstartedCounts);
    }

    [Fact]
    public async Task AFailedRead_ShowsTheRowWithoutASwitch_UntilTheNextOneAnswers()
    {
        _harness.Silo.On(HttpMethod.Get, EffectivePath, ScriptedSilo.Problem(500, "internal"));
        var setting = Create();
        using var page = Page(setting);
        await setting.StartAsync();

        Assert.True(page.ShowsUnstartedCounts);
        Assert.False(page.HasUnstartedCountsSwitch);
        Assert.Equal("Couldn't load this setting. Refresh the page to try again.", page.UnstartedCountsDescription);
        await setting.SetAsync(true);
        Assert.Empty(Saved);

        _harness.Answer(EffectivePath, Answer("true"));
        await setting.RefreshAsync();

        Assert.True(page.HasUnstartedCountsSwitch);
        Assert.True(page.CountsUnstarted);
        Assert.Equal(Description, page.UnstartedCountsDescription);
    }

    [Fact]
    public async Task AFailedReadAgain_KeepsTheChoiceAlreadyRead_AndSaysItMayBeOld()
    {
        _harness.Answer(EffectivePath, Answer("true"));
        var setting = Create();
        using var page = Page(setting);
        await setting.StartAsync();

        _harness.Silo.On(HttpMethod.Get, EffectivePath, ScriptedSilo.NetworkError());
        await setting.RefreshAsync();

        Assert.True(page.HasUnstartedCountsSwitch);
        Assert.True(page.CountsUnstarted);
        Assert.Equal("Couldn't load this setting. Refresh the page to try again.", page.UnstartedCountsDescription);
    }

    // The page reads again while a change is on its way, and the viewer changes their mind: the read answers with what the
    // first change left, which is not what they chose last.
    [Fact]
    public async Task AChangeWhileAReadWaits_IsNotPutBackByIt()
    {
        var setting = Create();
        await setting.StartAsync();
        var first = new TaskCompletionSource<HttpResponseMessage>();
        var second = new TaskCompletionSource<HttpResponseMessage>();
        _harness.Silo.On(HttpMethod.Put, ValuePath, () => first.Task, () => second.Task);
        _ = setting.SetAsync(true);
        var read = setting.RefreshAsync();
        _harness.Answer(EffectivePath, Answer("true"));

        var last = setting.SetAsync(false);
        first.SetResult(await ScriptedSilo.NoContent()());
        await read;

        Assert.False(setting.IsOn);
        second.SetResult(await ScriptedSilo.NoContent()());
        await last;
        Assert.False(setting.IsOn);
        Assert.Equal(["{\"value\":true}", "{\"value\":false}"], Saved);
    }

    [Fact]
    public async Task AnotherProfile_ReadsItsOwnChoice()
    {
        _harness.Answer(EffectivePath, Answer("true"));
        var setting = Create();
        await setting.StartAsync();
        Assert.True(setting.IsOn);

        var release = new TaskCompletionSource();
        _harness.Silo.On(HttpMethod.Get, EffectivePath, LibraryHarness.Held(release, Answer("false")));
        _harness.Session.ProfileId = "8";
        _harness.Session.RaiseChanged();
        Assert.False(setting.IsOn);
        Assert.False(setting.IsKnown);

        release.SetResult();
        await setting.Working;
        Assert.True(setting.IsKnown);
        Assert.False(setting.IsOn);
    }
}
