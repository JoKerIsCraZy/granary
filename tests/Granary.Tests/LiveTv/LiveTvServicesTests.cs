using Granary.Core.LiveTv;
using Granary.Core.ViewModels.LiveTv;
using Granary.Tests.Profiles;

namespace Granary.Tests.LiveTv;

/// <summary>What outlives the page: whether there is Live TV, the profile's time zone and how it left the page.</summary>
public sealed class LiveTvServicesTests : IDisposable
{
    private readonly LiveTvHarness _harness = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _harness.Dispose();

    [Fact]
    public async Task TheCapability_IsReadOnce_AndAgainWhenTheScheduleChanges()
    {
        await _harness.Feature.RefreshAsync(cancellationToken: Token);
        await _harness.Feature.RefreshAsync(cancellationToken: Token);
        Assert.Equal((true, 1), (_harness.Feature.IsAvailable, _harness.Library.Count(LiveTvHarness.Capabilities)));

        _harness.Changes.Report(new("x", IsSchedule: false));
        Assert.Equal(1, _harness.Library.Count(LiveTvHarness.Capabilities));
        _harness.Changes.Report(new("x", IsSchedule: true));
        await _harness.Feature.Rereading;
        Assert.Equal(2, _harness.Library.Count(LiveTvHarness.Capabilities));
    }

    [Fact]
    public async Task AServerWithoutLiveTv_HasNone_AndOneThatCannotBeAskedIsAskedLater()
    {
        _harness.Library.Answer(LiveTvHarness.Capabilities, ScriptedSilo.Problem(404, "not_found"));
        await _harness.Feature.RefreshAsync(cancellationToken: Token);
        Assert.True(_harness.Feature is { IsKnown: true, IsAvailable: false });

        _harness.Library.Session.ProfileId = "8";
        _harness.Library.Answer(LiveTvHarness.Capabilities, ScriptedSilo.NetworkError(), ScriptedSilo.Json(System.Net.HttpStatusCode.OK, TvPayloads.Available));
        await _harness.Feature.RefreshAsync(cancellationToken: Token);
        await _harness.Feature.RefreshAsync(cancellationToken: Token);
        Assert.True(_harness.Feature is { IsKnown: false, IsAvailable: false });

        _harness.Clock.Advance(TimeSpan.FromMinutes(1));
        await _harness.Feature.RefreshAsync(cancellationToken: Token);
        Assert.True(_harness.Feature.IsAvailable);
    }

    [Fact]
    public async Task AnAnswerThatCouldNotBeReadAgain_IsAskedForLater()
    {
        _harness.Library.Answer(LiveTvHarness.Capabilities, ScriptedSilo.Problem(404, "not_found"), ScriptedSilo.NetworkError(),
            ScriptedSilo.Json(System.Net.HttpStatusCode.OK, TvPayloads.Available));
        await _harness.Feature.RefreshAsync(cancellationToken: Token);
        await _harness.Feature.RefreshAsync(force: true, Token);
        await _harness.Feature.RefreshAsync(cancellationToken: Token);
        Assert.False(_harness.Feature.IsAvailable);

        _harness.Clock.Advance(TimeSpan.FromMinutes(1));
        await _harness.Feature.RefreshAsync(cancellationToken: Token);

        Assert.True(_harness.Feature.IsAvailable);
    }

    [Fact]
    public async Task TheDefaultZone_IsNobodysChoice_SoThisPcsIsShown()
    {
        _harness.Settings.Set(LiveTvTimeZone.Key, "\"UTC\"", "default");
        await _harness.TimeZone.RefreshAsync(Token);
        Assert.Null(_harness.TimeZone.Chosen);
        Assert.Equal(TvZone.OfDevice().Id, _harness.TimeZone.Zone.Id);

        _harness.Settings.Set(LiveTvTimeZone.Key, "\"Europe/Berlin\"");
        await _harness.TimeZone.RefreshAsync(Token);
        Assert.Equal("Europe/Berlin", _harness.TimeZone.Chosen);
    }

    [Fact]
    public async Task ChannelLogos_WaitForEachProfilesOwnChoice()
    {
        var logos = new LiveTvScreenLogos(_harness.Settings, _harness.Library.Logs.For<LiveTvScreenLogos>());
        _harness.Settings.Set(LiveTvScreenLogos.Key, "true", "default");
        Assert.False(logos.AreShown);
        await logos.RefreshAsync(Token);
        Assert.True(logos.AreShown);

        _harness.Settings.Owner = ("srv1", "1", "8");
        _harness.Settings.ReadGate = new TaskCompletionSource();
        var reading = logos.RefreshAsync(Token);
        Assert.False(logos.AreShown);
        _harness.Settings.ReadGate.SetResult();
        await reading;
        Assert.True(logos.AreShown);
    }

    [Fact]
    public async Task TheZoneDialog_SavesWhatWasPicked_AndNothingWhenItIsTheSame()
    {
        await _harness.TimeZone.RefreshAsync(Token);
        var page = await _harness.OpenAsync();
        var dialog = page.NewTimeZone();
        Assert.True(dialog.NamesZone);
        Assert.True(await dialog.SaveAsync());
        Assert.Empty(_harness.Settings.Writes);

        dialog.Find("America/New_York");
        Assert.Equal("America/New_York", Assert.Single(dialog.Matches).Id);
        dialog.Find("europe berlin");
        dialog.Choose(Assert.Single(dialog.Matches));
        Assert.True(await dialog.SaveAsync());
        Assert.Equal("save tv.timezone \"Europe/Berlin\"", Assert.Single(_harness.Settings.Writes));
        Assert.Equal("Europe/Berlin", page.Zone.Id);

        var again = page.NewTimeZone();
        again.FollowsDevice = true;
        Assert.True(await again.SaveAsync());
        Assert.Equal("reset tv.timezone", _harness.Settings.Writes[^1]);
    }

    [Fact]
    public async Task AZoneThatCannotBeSaved_LeavesTheTimes_AndSaysSo()
    {
        var page = await _harness.OpenAsync();
        string before = page.Zone.Id;
        _harness.Settings.Refuses = true;
        var dialog = page.NewTimeZone();
        dialog.Choose(new LiveTvZoneChoice("Europe/Berlin", "Berlin"));

        Assert.False(await dialog.SaveAsync());

        Assert.True(dialog is { HasError: true, IsSaving: false });
        Assert.Equal(before, page.Zone.Id);
    }

    [Fact]
    public async Task TheChoices_AreKeptByProfile_AndSurviveABrokenFile()
    {
        _harness.Choices.Remember(choice => choice with { Layout = OnNowLayout.List, Group = "News" });
        await _harness.Choices.Saving;
        Assert.Equal(new LiveTvChoice(OnNowLayout.List, Group: "News"), _harness.NewChoices().Current);

        _harness.Library.Session.ProfileId = "8";
        Assert.Equal(LiveTvChoice.None, _harness.NewChoices().Current);

        await File.WriteAllTextAsync(_harness.ChoicesPath, "{ not json", Token);
        _harness.Library.Session.ProfileId = "7";
        Assert.Equal(LiveTvChoice.None, _harness.NewChoices().Current);
    }

    [Fact]
    public void TheServersClock_IsFollowed_ButNotTheAnswersTravel()
    {
        var clock = _harness.ServerClock;
        clock.Note(_harness.Now.AddMilliseconds(100));
        Assert.Equal(TimeSpan.Zero, clock.Offset);

        clock.Note(_harness.Now.AddMinutes(3));
        Assert.Equal(_harness.Now.AddMinutes(3), clock.Now);
        clock.Note(default);
        Assert.Equal(TimeSpan.FromMinutes(3), clock.Offset);
    }
}
