using System.Text.Json;
using System.Text.Json.Serialization;
using Granary.Core.IO;
using Microsoft.Extensions.Logging;

namespace Granary.Core.Downloads;

/// <summary>
/// A name Granary made in the Readable folder: the download it is for, the link, the media file it names, that file's
/// identity (<see cref="IHardLinks.IdentityOf"/>) when it was made, and the download's revision then. A link is taken away only while the file there still has
/// that identity, so a file someone else put at the name stays.
/// </summary>
internal sealed record ReadableLink(string ServerEntryId, string AccountId, string ProfileId, string DownloadId, string Path, string Media,
    string Identity, string? SeriesId, long Revision)
{
    [JsonIgnore]
    public DownloadScope Scope => new(ServerEntryId, AccountId, ProfileId);
}

/// <summary>
/// <c>readable-names.json</c> in the data folder: every link Granary made in a Readable folder, and every folder it made
/// there, so it takes away only those. A file that cannot be read now is read again later; one that is no list is kept aside
/// as <c>readable-names.json.bad</c>, and the list starts empty.
/// </summary>
internal sealed class ReadableLedger(string path, ILogger logger)
{
    public List<ReadableLink> Links { get; } = [];

    public List<string> Folders { get; } = [];

    /// <summary>Reads the list; false when it cannot be read now, and nothing may be made or taken away until it is.</summary>
    public bool Load()
    {
        Links.Clear();
        Folders.Clear();
        try
        {
            // Read straight away: File.Exists says false also for a file it may not look at, which is not an empty list.
            var file = JsonSerializer.Deserialize(File.ReadAllBytes(path), ReadableLedgerJsonContext.Default.ReadableLedgerFile);
            Links.AddRange(file?.Links?.Where(IsWhole) ?? []);
            Folders.AddRange(file?.Folders?.Where(IsReadableFolder) ?? []);
            return true;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return true;
        }
        catch (JsonException ex)
        {
            logger.LogWarning("The list of names in the Readable folder is no list ({Failure}); it is kept aside", DownloadLog.Failure(ex));
            return SetAside();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("The list of names in the Readable folder could not be read ({Failure}); it is read again later", DownloadLog.Failure(ex));
            return false;
        }
    }

    // A list that is no list is kept for whoever wants to look, and does not come in the way of a new one.
    private bool SetAside()
    {
        try
        {
            // An earlier one kept aside stays as it is.
            string aside = File.Exists(path + ".bad") ? $"{path}.{Guid.NewGuid():N}.bad" : path + ".bad";
            File.Move(path, aside);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("The list of names in the Readable folder could not be kept aside ({Failure})", DownloadLog.Failure(ex));
            return false;
        }
    }

    /// <summary>Writes the list; false when it could not be.</summary>
    public bool Save()
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            byte[] json = JsonSerializer.SerializeToUtf8Bytes(new ReadableLedgerFile(Links, Folders), ReadableLedgerJsonContext.Default.ReadableLedgerFile);
            SafeFile.WriteWhole(path, temp => File.WriteAllBytes(temp, json));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The list holds for this run, and is written again with the next change.
            logger.LogWarning("The list of names in the Readable folder could not be saved ({Failure})", DownloadLog.Failure(ex));
            return false;
        }
    }

    // A folder from the file is used only when it is a full path in a Readable folder: no other folder is ever deleted.
    private static bool IsReadableFolder(string? folder) =>
        IsNormal(folder) && folder!.Split(System.IO.Path.DirectorySeparatorChar).Contains(ReadableNaming.Folder, StringComparer.OrdinalIgnoreCase);

    // A full path as Granary writes them, with no "..": anything else could name a folder outside the one it seems to.
    private static bool IsNormal(string? path)
    {
        try
        {
            return !string.IsNullOrEmpty(path) && System.IO.Path.IsPathFullyQualified(path)
                && string.Equals(System.IO.Path.GetFullPath(path), path, StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    // A link from the file is used only with all it needs, and full paths: anything else is never touched.
    private static bool IsWhole(ReadableLink? link) =>
        link is { ServerEntryId.Length: > 0, AccountId.Length: > 0, ProfileId.Length: > 0, DownloadId.Length: > 0, Identity.Length: > 0 }
        && IsNormal(link.Path) && IsNormal(link.Media);
}

/// <summary><c>readable-names.json</c>.</summary>
internal sealed record ReadableLedgerFile(IReadOnlyList<ReadableLink>? Links, IReadOnlyList<string>? Folders);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, WriteIndented = true)]
[JsonSerializable(typeof(ReadableLedgerFile))]
internal sealed partial class ReadableLedgerJsonContext : JsonSerializerContext;
