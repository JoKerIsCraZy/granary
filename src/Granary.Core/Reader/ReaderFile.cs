using System.Globalization;
using System.Text.Json;
using Granary.Core.Api.Catalog;
using Granary.Core.Texts;

namespace Granary.Core.Reader;

/// <summary>File identity stays a string even above the JavaScript integer limit.</summary>
public sealed record ReaderFile(string Id, string Name, string Format)
{
    internal bool NeedsConversion => Format is "mobi" or "azw" or "azw3";

    // FoliateBookReader.readerFileFormat and ItemDetail/EbookContent's order of preference.
    internal static string FormatOf(FileVersion version)
    {
        if (version.FileName?.EndsWith(".fb2.zip", StringComparison.OrdinalIgnoreCase) == true)
        {
            return "fbz";
        }
        string format = version.Container.Trim().TrimStart('.').ToLowerInvariant();
        return format is "zip" or "rar" or "" ? Path.GetExtension(version.FileName ?? "").TrimStart('.').ToLowerInvariant() : format;
    }

    internal static IReadOnlyList<ReaderFile> Files(IReadOnlyList<FileVersion> versions)
    {
        var files = new List<ReaderFile>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var version in versions)
        {
            if (version is null || !long.TryParse(version.FileId, NumberStyles.None, CultureInfo.InvariantCulture, out long id) || id <= 0 ||
                !seen.Add(version.FileId))
            {
                continue;
            }
            string format = FormatOf(version);
            if (format is "epub" or "pdf" or "cbz" or "cbr" or "fb2" or "fbz" or "mobi" or "azw" or "azw3")
            {
                string name = Path.GetFileName(version.FileName?.Replace('\\', '/')) ?? "";
                if (string.IsNullOrWhiteSpace(name))
                {
                    name = AppText.Get("web.reader.fileOption.unnamed", "id", version.FileId) + " · " + format.ToUpperInvariant();
                }
                files.Add(new(version.FileId, name, format));
            }
        }
        return files;
    }

    internal static ReaderFile? Choose(IReadOnlyList<ReaderFile> files, string? requested, string? saved) =>
        files.FirstOrDefault(f => f.Id == requested) ?? files.FirstOrDefault(f => f.Id == saved)
            ?? files.FirstOrDefault(f => f.Format == "epub") ?? files.FirstOrDefault();
}

/// <summary>Web stores fractions and CFIs, Android stores one-based pages or a ReflowLocator. Progress is the fallback.</summary>
public static class ReadingPlace
{
    internal static double Clamp(double value) => double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0;
    internal static string Location(double value) => "fraction:" + Clamp(value).ToString("R", CultureInfo.InvariantCulture);

    public static double Restore(string? location, double fallback, int pages)
    {
        string text = location?.Trim() ?? "";
        if (text.StartsWith("fraction:", StringComparison.Ordinal) &&
            double.TryParse(text.AsSpan(9), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value))
        {
            return Clamp(value);
        }
        if (text.StartsWith("page:", StringComparison.Ordinal) &&
            int.TryParse(text.AsSpan(5), NumberStyles.None, CultureInfo.InvariantCulture, out int page) && page > 0 && page <= pages)
        {
            return (page - 1d) / pages;
        }
        return Clamp(fallback);
    }

    internal static double Reflow(string? location, double fallback, ReaderBook book)
    {
        if (location?.TrimStart().StartsWith('{') == true && location.Length <= 8192)
        {
            try
            {
                using var json = JsonDocument.Parse(location);
                var obj = json.RootElement;
                if (obj.TryGetProperty("sectionIndex", out var section) && section.ValueKind == JsonValueKind.Number &&
                    section.TryGetInt32(out int index) && index >= 0 && index < book.Chapters.Count &&
                    obj.TryGetProperty("pageProgression", out var offset) && offset.ValueKind == JsonValueKind.Number &&
                    offset.TryGetDouble(out double local) && double.IsFinite(local))
                {
                    return book.Fraction(index, local);
                }
            }
            catch (JsonException)
            {
                // A location another client owns never makes the book unreadable.
            }
        }
        return Restore(location, fallback, 0);
    }
}
