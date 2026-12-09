using Granary.App.Interop;
using Granary.Core.Downloads;

namespace Granary.App.Services;

/// <summary>Windows' hard links for the Readable folder (<see cref="ReadableFolder"/>); Core's own has none.</summary>
public sealed class WindowsHardLinks : IHardLinks
{
    public bool TryCreate(string link, string target, out int error)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(link);
        ArgumentException.ThrowIfNullOrWhiteSpace(target);
        return HardLinks.Create(link, target, out error);
    }

    public string? IdentityOf(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return HardLinks.Identity(path);
    }

    public LinkRemoval TryRemove(string path, string identity, bool evenTheLastName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(identity);
        return HardLinks.RemoveIfSame(path, identity, evenTheLastName);
    }
}
