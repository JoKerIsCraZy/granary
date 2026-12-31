using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv.Watch;
using Granary.Tests.Fakes;

namespace Granary.Tests.LiveTv.Watch;

/// <summary>When the server is asked what a channel plays, and what the viewer has until it answers again.</summary>
public sealed class ChannelTunerTests : IDisposable
{
    private readonly ManualTimeProvider _clock = new();
    private readonly List<string> _asked = [];
    private readonly List<ChannelTune> _shown = [];
    private readonly List<Exception> _failures = [];
    private readonly ChannelTuner _tuner;
    private Func<string, Task<TvTune>> _answer;

    public ChannelTunerTests()
    {
        _answer = _ => Task.FromResult(Tv.OnAir(Now, Show("p1", 10)));
        _tuner = new ChannelTuner((channel, _) =>
        {
            _asked.Add(channel);
            return _answer(channel);
        }, static ex => ex is Granary.Core.Api.SiloApiException { Status: 404 }, _failures.Add, new ImmediateDispatcher(), _clock);
        _tuner.Changed += (_, state) => _shown.Add(state);
    }

    private DateTimeOffset Now => _clock.GetUtcNow();

    public void Dispose() => _tuner.Dispose();

    [Fact]
    public void AProgram_PlaysFromWhereTheChannelIs_AndTheNextIsAskedForAtItsEnd()
    {
        _tuner.Start("c1");
        var first = Assert.IsType<ChannelTune.OnAir>(_tuner.State);
        Assert.Equal((600.0, 660.0), (first.Tune.LivePosition(Now), first.Tune.LivePosition(Now.AddMinutes(1))));

        _answer = _ => Task.FromResult(Tv.OnAir(Now, Show("p2", 30), at: 0));
        _clock.Advance(TimeSpan.FromMinutes(10));
        Assert.Single(_asked);
        _clock.Advance(OnAirTune.SlotEndSlack);
        var second = Assert.IsType<ChannelTune.OnAir>(_tuner.State);
        Assert.Equal(("p2", 2), (second.Tune.Program.Id, _asked.Count));
        Assert.NotEqual(first.PlayKey, second.PlayKey);
    }

    [Fact]
    public void AServerWhoseClockRunsAhead_IsAskedByItsOwnTime()
    {
        _answer = _ => Task.FromResult(Tv.OnAir(Now.AddMinutes(4), Show("p1", 10)));
        _tuner.Start("c1");
        _clock.Advance(TimeSpan.FromMinutes(6) + OnAirTune.SlotEndSlack);
        Assert.Equal(2, _asked.Count);
    }

    [Fact]
    public void TheSameProgramAskedAgain_PlaysOn()
    {
        _tuner.Start("c1");
        var first = Assert.IsType<ChannelTune.OnAir>(_tuner.State);
        _tuner.Verify();
        Assert.Equal((first.PlayKey, 2), (Assert.IsType<ChannelTune.OnAir>(_tuner.State).PlayKey, _asked.Count));
    }

    [Fact]
    public void AFileThatEndsBeforeItsSlot_LeavesTheChannelBetweenPrograms()
    {
        _tuner.Start("c1");
        string play = Assert.IsType<ChannelTune.OnAir>(_tuner.State).PlayKey;
        _tuner.ProgramEnded("tv:c1:p0:0");
        Assert.IsType<ChannelTune.OnAir>(_tuner.State);

        _tuner.ProgramEnded(play);
        Assert.True(Assert.IsType<ChannelTune.Unavailable>(_tuner.State).IsBetween);
        // The schedule still names the program that is over: it is not started again.
        _tuner.Verify();
        Assert.True(Assert.IsType<ChannelTune.Unavailable>(_tuner.State).IsBetween);
    }

    [Fact]
    public void AFileThatEndsWithItsSlot_KeepsItsLastPictureUntilTheNextProgram()
    {
        _tuner.Start("c1");
        _clock.Advance(TimeSpan.FromMinutes(10) - TimeSpan.FromSeconds(4));
        _tuner.ProgramEnded(Assert.IsType<ChannelTune.OnAir>(_tuner.State).PlayKey);
        Assert.IsType<ChannelTune.OnAir>(_tuner.State);
    }

    [Fact]
    public void AQuestionThatFailedNearTheSlotsEnd_DoesNotHoldUpTheNextProgram()
    {
        _tuner.Start("c1");
        string play = Assert.IsType<ChannelTune.OnAir>(_tuner.State).PlayKey;
        _clock.Advance(TimeSpan.FromMinutes(10) - TimeSpan.FromSeconds(40));
        _answer = _ => throw new HttpRequestException("no route");
        _tuner.Verify();
        _clock.Advance(TimeSpan.FromSeconds(36));
        _tuner.ProgramEnded(play);

        _answer = _ => Task.FromResult(Tv.OnAir(Now, Show("p2", 10)));
        _clock.Advance(TimeSpan.FromSeconds(4) + OnAirTune.SlotEndSlack);

        Assert.Equal("p2", Assert.IsType<ChannelTune.OnAir>(_tuner.State).Tune.Program.Id);
    }

    [Fact]
    public void AnAnswerForAChannelTheViewerLeft_CountsForNothing()
    {
        var late = new TaskCompletionSource<TvTune>();
        _answer = channel => channel == "c1" ? late.Task : Task.FromResult(Tv.Live(Now));
        _tuner.Start("c1");
        _tuner.Start("c2");
        late.SetResult(Tv.OnAir(Now, Show("p1", 10)));
        Assert.Equal("c2", Assert.IsType<ChannelTune.Live>(_tuner.State).ChannelId);
        Assert.Equal(["c1", "c2", "c2"], _shown.Select(state => state.ChannelId));
    }

    [Fact]
    public void AServerThatDoesNotAnswer_IsAskedAgainLessAndLess_AndWhatPlaysGoesOn()
    {
        _answer = _ => throw new HttpRequestException("no route");
        _tuner.Start("c1");
        Assert.Equal(Now.AddSeconds(2), Assert.IsType<ChannelTune.Failed>(_tuner.State).RetryAt);
        _clock.Advance(TimeSpan.FromSeconds(2));
        Assert.Equal(Now.AddSeconds(5), Assert.IsType<ChannelTune.Failed>(_tuner.State).RetryAt);

        _answer = _ => Task.FromResult(Tv.OnAir(Now, Show("p1", 10)));
        _clock.Advance(TimeSpan.FromSeconds(5));
        Assert.IsType<ChannelTune.OnAir>(_tuner.State);

        _answer = _ => throw new HttpRequestException("no route");
        _tuner.Verify();
        Assert.IsType<ChannelTune.OnAir>(_tuner.State);
        Assert.Equal(3, _failures.Count);
    }

    [Fact]
    public void AChannelTheProfileDoesNotHave_IsGone_UntilItsChannelsChange()
    {
        _answer = _ => throw Tv.Problem(404, "not_found");
        _tuner.Start("c1");
        Assert.IsType<ChannelTune.NotFound>(_tuner.State);
        _tuner.Verify();
        _tuner.ScheduleMayHaveChanged(lineupChanged: false);
        _clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Single(_asked);

        _answer = _ => Task.FromResult(Tv.Live(Now));
        _tuner.ScheduleMayHaveChanged(lineupChanged: true);
        _clock.Advance(ChannelTuner.EventSettle);
        Assert.IsType<ChannelTune.Live>(_tuner.State);
    }

    [Fact]
    public void ANewSchedule_DoesNotInterruptTheProgramThatPlays()
    {
        _tuner.Start("c1");
        _tuner.ScheduleMayHaveChanged(lineupChanged: false);
        _clock.Advance(TimeSpan.FromSeconds(5));
        Assert.Single(_asked);
        _tuner.ScheduleMayHaveChanged(lineupChanged: true);
        _tuner.ScheduleMayHaveChanged(lineupChanged: true);
        _clock.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(2, _asked.Count);
    }

    [Fact]
    public void NothingOn_IsAskedAgainWhenTheServerSays()
    {
        _answer = _ => Task.FromResult(new TvTune("unavailable", Now, Reason: "no_program", RetryAfterSeconds: 90));
        _tuner.Start("c1");
        Assert.False(Assert.IsType<ChannelTune.Unavailable>(_tuner.State).IsBetween);
        _clock.Advance(TimeSpan.FromSeconds(89));
        Assert.Single(_asked);
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(2, _asked.Count);
    }

    private TvProgram Show(string id, int minutes) => Tv.Program(id, Now.AddMinutes(-10), Now.AddMinutes(minutes));
}
