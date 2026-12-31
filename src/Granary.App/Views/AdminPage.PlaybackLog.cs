using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Views;

public sealed partial class AdminPage
{
    private string? _requestedSession;

    // The logs page consumes the filter once. Opening the sidebar later starts without the previous report's session.
    private string? TakeLogSession()
    {
        string? session = _requestedSession;
        _requestedSession = null;
        return session;
    }

    private async void OpenPlaybackLog(Uri? server, string session)
    {
        if (string.IsNullOrWhiteSpace(session) || server is not { IsAbsoluteUri: true }
            || (server.Scheme != Uri.UriSchemeHttps && server.Scheme != Uri.UriSchemeHttp))
        {
            return;
        }
        if (Lists.SelectMany(list => list.Items.OfType<ListViewItem>()).Any(item => item.Tag as string == "logs"))
        {
            _requestedSession = session;
            Open("logs");
            return;
        }
        // Until the native log view is installed, use the same deep link as AdminDiagnostics.tsx.
        try
        {
            var builder = new UriBuilder(server) { UserName = "", Password = "", Fragment = "" };
            builder.Path = builder.Path.TrimEnd('/') + "/admin/logs";
            builder.Query = "playback_session_id=" + Uri.EscapeDataString(session) + "&focus=playback";
            await Windows.System.Launcher.LaunchUriAsync(builder.Uri);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"The playback log could not be opened: {ex.GetType().Name}");
        }
    }
}
