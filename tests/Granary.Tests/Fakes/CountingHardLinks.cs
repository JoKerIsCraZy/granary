using Granary.App.Services;
using Granary.Core.Downloads;

namespace Granary.Tests.Fakes;

/// <summary>
/// Windows' own hard links (<see cref="WindowsHardLinks"/>) in the test's folder, counted, and failing when a test says:
/// <see cref="Refuses"/> plays a drive that has no hard links, <see cref="FailNext"/> one failure that passes.
/// </summary>
internal sealed class CountingHardLinks : IHardLinks
{
    // ERROR_INVALID_FUNCTION, as FAT32 and exFAT answer.
    private const int NoHardLinks = 1;

    private readonly WindowsHardLinks _windows = new();
    private int _creates;

    /// <summary>Every link fails, as on a FAT32 drive.</summary>
    public bool Refuses { get; set; }

    /// <summary>The next link fails with this error code, once; 0 for none.</summary>
    public int FailNext { get; set; }

    public int Creates => Volatile.Read(ref _creates);

    public bool TryCreate(string link, string target, out int error)
    {
        Interlocked.Increment(ref _creates);
        if (Refuses)
        {
            error = NoHardLinks;
            return false;
        }
        if (FailNext != 0)
        {
            error = FailNext;
            FailNext = 0;
            return false;
        }
        return _windows.TryCreate(link, target, out error);
    }

    public string? IdentityOf(string path) => _windows.IdentityOf(path);

    public LinkRemoval TryRemove(string path, string identity) => _windows.TryRemove(path, identity);
}
