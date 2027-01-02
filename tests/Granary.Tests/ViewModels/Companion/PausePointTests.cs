using Granary.Core.Playback;
using Granary.Core.ViewModels.Player.Companion;
using Granary.Tests.Fakes;

namespace Granary.Tests.ViewModels.Companion;

/// <summary>The place "So far" tells the story up to.</summary>
public sealed class PausePointTests
{
    private readonly ManualTimeProvider _clock = new();

    [Theory]
    [InlineData(90, null)]
    [InlineData(98.5, 100)]
    public void AWatchPartyThatGoesBackBeforeThePausesReportIsTaken_LeavesNoPoint(double to, int? expected)
    {
        var point = new PausePoint(_clock, TestContext.Current.CancellationToken, () => { });
        point.Begin(1, 100);

        point.Moved(to);
        point.Accept(new AcceptedReport("sess-1", 100, true, 1));
        _clock.Advance(TimeSpan.FromSeconds(2));

        Assert.Equal(expected, point.Point);
    }
}
