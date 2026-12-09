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
    private int _identityReads;

    /// <summary>Every link fails, as on a FAT32 drive.</summary>
    public bool Refuses { get; set; }

    /// <summary>The next link fails with this error code, once; 0 for none.</summary>
    public int FailNext { get; set; }

    /// <summary>Every link fails with this error code, as a folder that takes none for now; 0 for none.</summary>
    public int FailAll { get; set; }

    /// <summary>No file's identity can be read, as on FAT32 and exFAT, which have none.</summary>
    public bool NoIdentities { get; set; }

    /// <summary>The next identity asked for cannot be read, once, as of a file that went that moment.</summary>
    public bool NoNextIdentity { get; set; }

    /// <summary>How often an identity was asked for.</summary>
    public int IdentityReads => Volatile.Read(ref _identityReads);

    public int Creates => Volatile.Read(ref _creates);

    public bool TryCreate(string link, string target, out int error)
    {
        Interlocked.Increment(ref _creates);
        if (Refuses)
        {
            error = NoHardLinks;
            return false;
        }
        if (FailAll != 0)
        {
            error = FailAll;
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

    public string? IdentityOf(string path)
    {
        Interlocked.Increment(ref _identityReads);
        if (NoNextIdentity)
        {
            NoNextIdentity = false;
            return null;
        }
        return NoIdentities ? null : _windows.IdentityOf(path);
    }

    /// <summary>Called before each name is taken away, with its path: what happens elsewhere while a run is under way.</summary>
    public Action<string>? BeforeRemove { get; set; }

    public LinkRemoval TryRemove(string path, string identity, bool evenTheLastName)
    {
        BeforeRemove?.Invoke(path);
        return _windows.TryRemove(path, identity, evenTheLastName);
    }
}
