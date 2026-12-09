using System.Security.Cryptography;
using Granary.Core.Downloads;

namespace Granary.Tests.Fakes;

/// <summary>
/// Hard links as copies: a "link" is a copy of its file, and a file's identity is its content, so a link and its file are
/// the same file while a file someone else put there is not. <see cref="Refuses"/> plays a drive that has no hard links.
/// </summary>
internal sealed class CopyingHardLinks : IHardLinks
{
    private int _creates;

    /// <summary>Every link fails, as on a FAT32 drive (ERROR_INVALID_FUNCTION).</summary>
    public bool Refuses { get; set; }

    public int Creates => Volatile.Read(ref _creates);

    public bool TryCreate(string link, string target, out int error)
    {
        Interlocked.Increment(ref _creates);
        if (Refuses)
        {
            error = 1;
            return false;
        }
        if (File.Exists(link) || Directory.Exists(link))
        {
            error = 183;
            return false;
        }
        File.Copy(target, link);
        error = 0;
        return true;
    }

    public string? IdentityOf(string path)
    {
        try
        {
            return Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
