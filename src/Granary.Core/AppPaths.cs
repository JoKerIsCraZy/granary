namespace Granary.Core;

/// <summary>
/// Where Granary keeps its files: servers, secrets, device id and logs. Setting <c>GRANARY_DATA_DIR</c>
/// moves all of them, so a test run or a second instance never touches the user's own data.
/// </summary>
public static class AppPaths
{
    public const string DataDirectoryVariable = "GRANARY_DATA_DIR";

    public static string DataDirectory =>
        Environment.GetEnvironmentVariable(DataDirectoryVariable) is { Length: > 0 } custom
            ? Path.GetFullPath(custom)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Granary");

    /// <summary>The trailer player's browser profile (WebView2's user data folder), apart from everything else.</summary>
    public static string WebView2Directory => Path.Combine(DataDirectory, "WebView2");

    /// <summary>
    /// The browser profile of plugins' pages (sidebar, Apps). Apart from the trailer's: WebView2 refuses one folder to two
    /// browsers started with different options.
    /// </summary>
    public static string PluginAppsDirectory => Path.Combine(DataDirectory, "WebView2Apps");
}
