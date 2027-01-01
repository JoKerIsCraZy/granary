using Granary.Core.Api;
using Granary.Core.Playback;
using Granary.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;

namespace Granary.Tests.Playback;

/// <summary>When the seek-bar previews are asked for again (docs/api-contract.md, 11.4).</summary>
public sealed class TrickplayReadsTests
{
    private readonly ManualTimeProvider _time = new();
    private int _reads;

    private TrickplayReads Create(Func<PlayerTrickplay?> answer, bool isStream) => new(_ =>
    {
        _reads++;
        return Task.FromResult(answer());
    }, _ => { }, new ImmediateDispatcher(), _time, NullLogger.Instance, isStream ? TrickplayReads.WhileNone : null);

    private static PlayerTrickplay? Failing(int status) => throw new SiloApiException(status, ApiProblem.FromStatus(status));

    [Theory]
    [InlineData(404, true, 5)]
    [InlineData(404, false, null)]
    [InlineData(503, true, 1)]
    [InlineData(503, false, 1)]
    [InlineData(403, true, null)]
    public void AfterAFailure_TheWaitFollowsWhatItMeans(int status, bool isStream, int? minutes)
    {
        using var reads = Create(() => Failing(status), isStream);

        reads.Start();

        Assert.Equal(1, _reads);
        Assert.Equal(minutes, _time.NextDue?.TotalMinutes);
    }

    [Theory]
    [InlineData(true, 5)]
    [InlineData(false, null)]
    public void PreviewsThatCannotBeShown_CountAsNone(bool isStream, int? minutes)
    {
        using var reads = Create(() => null, isStream);

        reads.Start();

        Assert.Equal(minutes, _time.NextDue?.TotalMinutes);
    }

    [Fact]
    public void WhileThereAreNone_AStreamAsksEveryFiveMinutes_AndNoSooner()
    {
        using var reads = Create(() => Failing(404), isStream: true);
        reads.Start(available: false);

        for (int asked = 0; asked < 3; asked++)
        {
            _time.Advance(TrickplayReads.WhileNone - TimeSpan.FromSeconds(1));
            Assert.Equal(asked, _reads);
            _time.Advance(TimeSpan.FromSeconds(1));
            Assert.Equal(asked + 1, _reads);
        }
    }

    [Fact]
    public void OnceTheyEnd_NothingIsAskedFor()
    {
        var reads = Create(() => Failing(404), isStream: true);
        reads.Start(available: false);

        reads.Dispose();
        _time.Advance(TrickplayReads.WhileNone * 3);

        Assert.Equal(0, _reads);
    }
}
