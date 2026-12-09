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

    /// <summary>
    /// Takes the name <paramref name="path"/> away, but only while the file there is the one <paramref name="identity"/>
    /// tells (<see cref="IdentityOf"/>): looked at and deleted through one open file, so nothing put there in between is
    /// ever deleted. A folder, a symbolic link or a junction at the name is never followed and never removed. The file's
    /// other names stay, and so does what a player that has it open still reads. Without
    /// <paramref name="evenTheLastName"/>, a name that is the only one the file has left stays too: it is then the only copy.
    /// </summary>
    LinkRemoval TryRemove(string path, string identity, bool evenTheLastName);
}

/// <summary>What <see cref="IHardLinks.TryRemove"/> did.</summary>
public enum LinkRemoval
{
    /// <summary>The name is gone.</summary>
    Removed,

    /// <summary>
    /// Nothing was deleted, and nothing is left to do: nothing is at the name, something else is, which stays, or it is the
    /// file's last name and that was to stay.
    /// </summary>
    Left,

    /// <summary>It cannot be told or deleted now, as while a program holds the file without letting it be deleted: try again later.</summary>
    NotNow,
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

    public LinkRemoval TryRemove(string path, string identity, bool evenTheLastName) => LinkRemoval.Left;
}
