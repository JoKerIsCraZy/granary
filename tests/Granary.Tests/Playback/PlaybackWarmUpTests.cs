using Granary.Core.Abstractions;
using Granary.Core.Playback;
using Granary.Tests.Auth;
using Granary.Tests.Fakes;

namespace Granary.Tests.Playback;

public sealed class PlaybackWarmUpTests
{
    private readonly ManualTimeProvider _time = new();
    private readonly LogSink _logs = new();
    private readonly List<string> _made = [];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ATitlesPage_MakesThePlayerReady_OnceThePageHadItsMoment()
    {
        var warmUp = Create(() => _made.Add("engine"), () => _made.Add("decoders"));

        warmUp.Shown(AppRoute.Item);
        await _time.WaitForTimerAsync(Token);
        Assert.Empty(_made);
        _time.Advance(PlaybackWarmUp.Settle);
        await warmUp.Running;

        Assert.Equal(["engine", "decoders"], _made);
    }

    [Theory]
    [InlineData(AppRoute.Home)]
    [InlineData(AppRoute.Library)]
    [InlineData(AppRoute.Settings)]
    [InlineData(AppRoute.Player)]
    public void BrowsingAlone_StartsNoPlayer(AppRoute route)
    {
        var warmUp = Create(() => _made.Add("engine"));

        warmUp.Shown(route);

        Assert.True(warmUp.Running.IsCompleted);
        Assert.Null(_time.NextDue);
    }

    [Fact]
    public async Task TheNextTitlesPage_DoesNothingMore()
    {
        var warmUp = Create(() => _made.Add("engine"));
        warmUp.Shown(AppRoute.Item);
        await _time.WaitForTimerAsync(Token);
        _time.Advance(PlaybackWarmUp.Settle);
        await warmUp.Running;

        warmUp.Shown(AppRoute.Item);
        await warmUp.Running;

        Assert.Equal(["engine"], _made);
        Assert.Null(_time.NextDue);
    }

    // libmpv missing, say: the Play that follows says so, and the page the viewer is on never does.
    [Fact]
    public async Task AStepThatFails_IsLeftToThePlay_AndTheOthersGoOn()
    {
        var warmUp = Create(() => throw new DllNotFoundException("libmpv-2.dll"), () => _made.Add("decoders"));

        warmUp.Shown(AppRoute.Downloads);
        await _time.WaitForTimerAsync(Token);
        _time.Advance(PlaybackWarmUp.Settle);
        await warmUp.Running;

        Assert.Equal(["decoders"], _made);
        Assert.Contains(_logs.Lines, line => line.Contains(nameof(DllNotFoundException), StringComparison.Ordinal));
    }

    private PlaybackWarmUp Create(params Action[] steps) => new(steps, _time, _logs.For<PlaybackWarmUp>());
}
