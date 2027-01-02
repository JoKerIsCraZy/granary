using Granary.Core.Playback;

namespace Granary.Tests.Fakes;

/// <summary>The sound devices a test says are connected.</summary>
internal sealed class FakeSoundDevices(params SoundDevice[] devices) : ISoundDevices
{
    public Exception? FailWith { get; set; }

    public Task<IReadOnlyList<SoundDevice>> ReadAsync(CancellationToken cancellationToken) =>
        FailWith is { } failure ? Task.FromException<IReadOnlyList<SoundDevice>>(failure) : Task.FromResult<IReadOnlyList<SoundDevice>>(devices);
}
