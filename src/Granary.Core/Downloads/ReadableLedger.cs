using System.Text.Json;
using System.Text.Json.Serialization;
using Granary.Core.IO;
using Microsoft.Extensions.Logging;

namespace Granary.Core.Downloads;

/// <summary>
/// A name Granary made in the Readable folder: the download it is for, the link, the media file it names and that file's
/// identity (<see cref="IHardLinks.IdentityOf"/>) when it was made. A link is taken away only while the file there still has
/// that identity, so a file someone else put at the name stays.
/// </summary>
internal sealed record ReadableLink(string ServerEntryId, string AccountId, string ProfileId, string DownloadId, string Path, string Media,
    string Identity, string? SeriesId)
{
    [JsonIgnore]
    public DownloadScope Scope => new(ServerEntryId, AccountId, ProfileId);
}

/// <summary>
/// <c>readable-names.json</c> in the data folder: every link Granary made in a Readable folder, and every folder it made
/// there, so it takes away only those. A file that cannot be read counts as empty: nothing is taken away then.
/// </summary>
internal sealed class ReadableLedger(string path, ILogger logger)
{
    public List<ReadableLink> Links { get; } = [];

    public List<string> Folders { get; } = [];

    public void Load()
    {
        try
        {
            if (!File.Exists(path))
            {
                return;
            }
            var file = JsonSerializer.Deserialize(File.ReadAllBytes(path), ReadableLedgerJsonContext.Default.ReadableLedgerFile);
            Links.AddRange(file?.Links?.Where(IsWhole) ?? []);
            Folders.AddRange(file?.Folders?.Where(f => !string.IsNullOrEmpty(f) && System.IO.Path.IsPathFullyQualified(f)) ?? []);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            logger.LogWarning("The list of names in the Readable folder could not be read ({Failure}); none is taken away", DownloadLog.Failure(ex));
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            byte[] json = JsonSerializer.SerializeToUtf8Bytes(new ReadableLedgerFile(Links, Folders), ReadableLedgerJsonContext.Default.ReadableLedgerFile);
            SafeFile.WriteWhole(path, temp => File.WriteAllBytes(temp, json));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The list holds for this run, and is written again with the next change.
            logger.LogWarning("The list of names in the Readable folder could not be saved ({Failure})", DownloadLog.Failure(ex));
        }
    }

    // A link from the file is used only with all it needs, and full paths: anything else is never touched.
    private static bool IsWhole(ReadableLink? link) =>
        link is { ServerEntryId.Length: > 0, AccountId.Length: > 0, ProfileId.Length: > 0, DownloadId.Length: > 0, Identity.Length: > 0 }
        && System.IO.Path.IsPathFullyQualified(link.Path) && System.IO.Path.IsPathFullyQualified(link.Media);
}

/// <summary><c>readable-names.json</c>.</summary>
internal sealed record ReadableLedgerFile(IReadOnlyList<ReadableLink>? Links, IReadOnlyList<string>? Folders);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, WriteIndented = true)]
[JsonSerializable(typeof(ReadableLedgerFile))]
internal sealed partial class ReadableLedgerJsonContext : JsonSerializerContext;
