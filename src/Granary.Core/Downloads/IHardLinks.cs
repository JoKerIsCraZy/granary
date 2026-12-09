namespace Granary.Core.Downloads;

/// <summary>
/// Hard links, for the Readable folder (<see cref="ReadableFolder"/>): a second name for a download's media file that takes no
/// space. The app puts in Windows' own (<c>CreateHardLinkW</c>); only NTFS has them, and only on one volume.
/// </summary>
public interface IHardLinks
{
    /// <summary>
    /// Makes <paramref name="link"/> a second name of the file <paramref name="target"/>. False, with the system's error code,
    /// when it cannot: a name that is taken (never overwritten), another volume, or a file system without hard links.
    /// </summary>
    bool TryCreate(string link, string target, out int error);

    /// <summary>
    /// What tells the file at <paramref name="path"/> apart from every other on this PC, the same for each of its names; null
    /// when it cannot be read. A link at a symbolic link or junction is not followed.
    /// </summary>
    string? IdentityOf(string path);
}

/// <summary>Core's own <see cref="IHardLinks"/>: none, so the Readable folder stays empty where the app does not put in Windows'.</summary>
public sealed class NoHardLinks : IHardLinks
{
    // ERROR_NOT_SUPPORTED.
    private const int NotSupported = 50;

    public bool TryCreate(string link, string target, out int error)
    {
        error = NotSupported;
        return false;
    }

    public string? IdentityOf(string path) => null;
}
