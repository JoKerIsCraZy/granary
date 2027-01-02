using Granary.Core.Api;
using Granary.Core.ViewModels.Player.Companion;
using Granary.Tests.Fakes;

namespace Granary.Tests.ViewModels.Companion;

/// <summary>When a read of the companion's goes out again.</summary>
public sealed class CompanionQueryTests
{
    private const string Preparing = "preparing";
    private const string Ready = "ready";

    private readonly ManualTimeProvider _clock = new();
    private readonly Queue<object> _answers = new();

    [Theory]
    [InlineData(null, new[] { 1, 2 })]
    [InlineData(20, new[] { 20, 20 })]
    [InlineData(60, new[] { 60, 60 })]
    public async Task ABusyServer_IsAskedAgain_WhenItSaysSo(int? retryAfter, int[] expected)
    {
        Answer(Busy(retryAfter), Busy(retryAfter), Ready);
        var query = Query();

        var reading = query.RefreshAsync();
        var waits = new[] { await NextAsync(), await NextAsync() };
        await reading;

        Assert.Equal(expected, waits);
        Assert.Equal(Ready, query.Data);
    }

    [Theory]
    [InlineData(null, 3)]
    [InlineData(20, 20)]
    public async Task WhileTheServerPrepares_AFailedReadWaitsAsLongAsTheServerAsks(int? retryAfter, int expected)
    {
        Answer(Preparing, Busy(retryAfter), Busy(retryAfter), Busy(retryAfter), Ready);
        var query = Query();

        await query.RefreshAsync();
        Assert.Equal(3, await NextAsync());
        await NextAsync();
        await NextAsync();
        Assert.Equal(expected, await NextAsync());
        await _clock.WaitUntilAsync(() => _clock.NextDue is null, TestContext.Current.CancellationToken);

        Assert.Empty(_answers);
        Assert.False(query.HasFailed);
    }

    private async Task<int> NextAsync() => (int)(await _clock.FireNextTimerAsync(TestContext.Current.CancellationToken)).TotalSeconds;

    private void Answer(params object[] answers)
    {
        foreach (object answer in answers)
        {
            _answers.Enqueue(answer);
        }
    }

    private static SiloApiException Busy(int? retryAfter) =>
        new(503, ApiProblem.FromStatus(503), retryAfter is { } seconds ? TimeSpan.FromSeconds(seconds) : null);

    private CompanionQuery<string> Query() => new(
        _ => _answers.Dequeue() is var answer && answer is Exception failure ? Task.FromException<string>(failure) : Task.FromResult((string)answer),
        data => data == Preparing, () => { }, () => 0, _clock, TestContext.Current.CancellationToken);
}
