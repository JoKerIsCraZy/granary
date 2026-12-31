using System.Globalization;

namespace Granary.Core.ViewModels.Settings;

/// <summary>The custom dates repeat every year. Silo resolves list URLs, never the native client.</summary>
public sealed record HomeHoliday(string Name, string Start, string End, string ListUrl)
{
    public static bool ValidDate(string value) => DateOnly.TryParseExact("2000-" + value,
        "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    public bool Valid => !string.IsNullOrWhiteSpace(Name) && ValidDate(Start) && ValidDate(End) &&
        Uri.TryCreate(ListUrl, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http" &&
        uri.UserInfo.Length == 0 && !ListUrl.Split('/', 4).Take(3).Any(segment => segment.Contains('@', StringComparison.Ordinal)) &&
        uri.Port is 80 or 443 && uri.Host.TrimEnd('.') is "mdblist.com" or "www.mdblist.com"
        && uri.AbsolutePath.StartsWith("/lists/", StringComparison.Ordinal);
}
