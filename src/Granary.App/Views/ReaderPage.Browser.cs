using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Granary.Core;
using Granary.Core.Reader;
using Granary.Core.Texts;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Web.WebView2.Core;
using Windows.Storage.Streams;

namespace Granary.App.Views;

/// <summary>WebView2 only typesets already filtered text. Every resource comes from this process.</summary>
public sealed partial class ReaderPage
{
    private const string AssetHeaders = "\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff";
    private static readonly Lazy<byte[]> Typesetter = new(() =>
    {
        using var stream = typeof(ReaderPage).Assembly.GetManifestResourceStream("Granary.App.Reader.Surface.js")!;
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    });
    private WebView2? _web;
    // An event's sender is never this object: WebView2 wraps its browser anew for each event. The handlers go by this one,
    // and CloseText takes them off before it is let go.
    private CoreWebView2? _core;
    private CoreWebView2Environment? _environment;
    private bool _connected;
    private int _serial;
    private (int Start, int Length)? _selection;

    private async Task StartTextAsync(ReaderBook book, CancellationToken ct)
    {
        var web = new WebView2 { FlowDirection = FlowDirection.LeftToRight, Opacity = 0, AllowDrop = false };
        _web = web;
        TextHost.Children.Add(web);
        var options = new CoreWebView2EnvironmentOptions();
        var environment = await CoreWebView2Environment.CreateWithOptionsAsync("",
            Path.Combine(AppPaths.WebView2Directory, "Reader"), options);
        if (ct.IsCancellationRequested)
        {
            return;
        }
        var controller = environment.CreateCoreWebView2ControllerOptions();
        controller.IsInPrivateModeEnabled = true;
        await web.EnsureCoreWebView2Async(environment, controller);
        if (ct.IsCancellationRequested || !ReferenceEquals(book, _vm.Book))
        {
            web.Close();
            return;
        }
        var core = web.CoreWebView2 ?? throw new InvalidOperationException();
        _environment = environment;
        _core = core;
        var settings = core.Settings;
        settings.AreDevToolsEnabled = false;
        settings.AreDefaultContextMenusEnabled = false;
        settings.AreDefaultScriptDialogsEnabled = false;
        settings.AreHostObjectsAllowed = false;
        settings.AreBrowserAcceleratorKeysEnabled = false;
        settings.IsGeneralAutofillEnabled = false;
        settings.IsPasswordAutosaveEnabled = false;
        settings.IsBuiltInErrorPageEnabled = false;
        settings.IsStatusBarEnabled = false;
        settings.IsScriptEnabled = true;
        settings.IsWebMessageEnabled = true;
        core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        core.WebResourceRequested += ResourceRequested;
        core.NavigationStarting += static (_, e) => e.Cancel = e.Uri != ReaderSurface.Url;
        core.FrameNavigationStarting += static (_, e) => e.Cancel = true;
        core.NewWindowRequested += static (_, e) => e.Handled = true;
        core.PermissionRequested += static (_, e) => e.State = CoreWebView2PermissionState.Deny;
        core.DownloadStarting += static (_, e) => e.Cancel = true;
        core.LaunchingExternalUriScheme += static (_, e) => e.Cancel = true;
        core.BasicAuthenticationRequested += static (_, e) => e.Cancel = true;
        core.WebMessageReceived += Received;
        core.ProcessFailed += BrowserFailed;
        core.NavigationCompleted += NavigationComplete;
        core.Navigate(ReaderSurface.Url);
    }

    private void BrowserFailed(CoreWebView2 sender, CoreWebView2ProcessFailedEventArgs args)
    {
        if (_core is not null)
        {
            Failed(T("error.openFailed"));
        }
    }

    private void NavigationComplete(CoreWebView2 sender, CoreWebView2NavigationCompletedEventArgs args)
    {
        if (_core is not null && !args.IsSuccess)
        {
            Failed(T("error.openFailed"));
        }
    }

    private void CloseText()
    {
        if (_core is { } core)
        {
            _core = null;
            core.WebResourceRequested -= ResourceRequested;
            core.WebMessageReceived -= Received;
            core.ProcessFailed -= BrowserFailed;
            core.NavigationCompleted -= NavigationComplete;
        }
        _connected = false;
        _environment = null;
        if (_web is { } web)
        {
            _web = null;
            TextHost.Children.Remove(web);
            web.Close();
        }
    }

    private async void ResourceRequested(CoreWebView2 sender, CoreWebView2WebResourceRequestedEventArgs args)
    {
        if (_core is not { } core || _environment is not { } environment || _vm.Book is not { IsText: true } book || _render is null)
        {
            return;
        }
        var ct = _render.Token;
        // Deny by default, even for a bad image or a request racing a file switch.
        args.Response = environment.CreateWebResourceResponse(null, 404, "Not Found", "Cache-Control: no-store");
        if (args.Request.Method != "GET")
        {
            return;
        }
        string uri = args.Request.Uri;
        if (uri == ReaderSurface.Url)
        {
            Serve(Encoding.UTF8.GetBytes(ReaderSurface.Html), ReaderSurface.Headers);
        }
        else if (uri == ReaderSurface.Script)
        {
            Serve(Typesetter.Value, "Content-Type: text/javascript; charset=utf-8" + AssetHeaders);
        }
        else if (ReaderSurface.Image(uri, book.PageCount) is int number)
        {
            var deferral = args.GetDeferral();
            try
            {
                var bytes = await Task.Run(() => book.PageImage(number, ct), ct);
                if (!ct.IsCancellationRequested && ReferenceEquals(_core, core) && ImageType(bytes) is { } type)
                {
                    Serve(bytes, "Content-Type: " + type + AssetHeaders);
                }
            }
            catch (Exception)
            {
                // The chapter remains readable without a corrupt illustration.
            }
            finally
            {
                deferral.Complete();
            }
        }

        void Serve(byte[] bytes, string headers) => args.Response = environment.CreateWebResourceResponse(
            new MemoryStream(bytes, writable: false).AsRandomAccessStream(), 200, "OK", headers);
    }

    private static string? ImageType(ReadOnlySpan<byte> data)
    {
        if (data is [137, 80, 78, 71, 13, 10, 26, 10, ..])
        {
            return "image/png";
        }
        if (data is [255, 216, 255, ..])
        {
            return "image/jpeg";
        }
        if (data.StartsWith("GIF89a"u8) || data.StartsWith("GIF87a"u8))
        {
            return "image/gif";
        }
        if (data.Length > 12 && data.StartsWith("RIFF"u8) && data[8..].StartsWith("WEBP"u8))
        {
            return "image/webp";
        }
        if (data.Length > 12 && data[4..].StartsWith("ftypavif"u8))
        {
            return "image/avif";
        }
        if (data.StartsWith("BM"u8))
        {
            return "image/bmp";
        }
        return null;
    }

    private void Received(CoreWebView2 sender, CoreWebView2WebMessageReceivedEventArgs args)
    {
        if (_core is not { } core || args.Source != ReaderSurface.Url || !_vm.Ready || _vm.Book is not { IsText: true } book)
        {
            return;
        }
        try
        {
            string json = args.WebMessageAsJson;
            if (json.Length > 1024)
            {
                return;
            }
            using var document = JsonDocument.Parse(json);
            var m = document.RootElement;
            string? type = m.GetProperty("type").GetString();
            if (type == "ready" && !_connected)
            {
                _connected = true;
                var location = book.Locate(_vm.Progress);
                ShowChapter(location.Chapter, location.Offset);
                return;
            }
            if (!_connected || m.GetProperty("serial").GetInt32() != _serial)
            {
                return;
            }
            switch (type)
            {
                case "shown":
                    _web!.Opacity = 1;
                    Ready();
                    break;
                case "back":
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        if (ReferenceEquals(_core, core))
                        {
                            Back();
                        }
                    });
                    break;
                case "moved":
                    _vm.Move(book.Fraction(_chapter, m.GetProperty("place").GetDouble()));
                    break;
                case "edge":
                    int direction = m.GetProperty("direction").GetInt32();
                    if (direction is 1 or -1)
                    {
                        int target = _chapter + direction;
                        if (target >= 0 && target < book.Chapters.Count)
                        {
                            double offset = direction < 0 ? .999999 : 0;
                            ShowChapter(target, offset);
                            _vm.Move(book.Fraction(target, offset));
                        }
                        else if (direction > 0)
                        {
                            _vm.Move(1);
                        }
                    }
                    break;
                case "chapter":
                    int index = m.GetProperty("index").GetInt32();
                    if (index >= 0 && index < book.Chapters.Count)
                    {
                        Seek(book.Fraction(index, 0));
                    }
                    break;
                case "selection":
                    int start = m.GetProperty("start").GetInt32();
                    int length = m.GetProperty("length").GetInt32();
                    _selection = start >= 0 && length is > 0 and <= 8192 && start <= book.Chapters[_chapter].Text.Length - length
                        ? (start, length) : null;
                    Highlight.Visibility = Show(_selection.HasValue && _vm.CanAnnotate);
                    break;
            }
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            // An unrecognized browser message is never a reader command.
        }
    }

    private void ShowChapter(int index, double place, ReaderHit? find = null)
    {
        if (!_connected || _vm.Book is not { IsText: true } book)
        {
            return;
        }
        if (_chapter != index)
        {
            StopAudio();
        }
        _chapter = index;
        _selection = null;
        Highlight.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
        _serial++;
        var chapter = book.Chapters[index];
        Post(new()
        {
            ["type"] = "chapter", ["title"] = chapter.Title, ["language"] = AppText.Language.Tag,
            ["html"] = chapter.Html, ["place"] = place, ["marks"] = Marks(),
            ["settings"] = JsonNode.Parse(_vm.Settings.ForDisplay()),
            ["find"] = find is null ? null : new JsonObject { ["start"] = find.Offset, ["length"] = _query.Trim().Length },
        });
    }

    private JsonArray Marks()
    {
        var list = new JsonArray();
        if (_vm.Book is { IsText: true } book && _vm.File is { } file)
        {
            foreach (var note in _vm.Notes)
            {
                if (ReaderSurface.Highlight(note, file, book, _chapter) is { } mark)
                {
                    list.Add((JsonNode)new JsonObject { ["start"] = mark.Start, ["length"] = mark.Length });
                }
            }
        }
        return list;
    }

    private void SendMarks()
    {
        if (_connected)
        {
            Post(new() { ["type"] = "marks", ["marks"] = Marks() });
        }
    }

    private void SendTurn(int direction) => Post(new() { ["type"] = "turn", ["direction"] = direction });

    private void Post(JsonObject message)
    {
        if (_connected && _core is { } core)
        {
            message["serial"] = _serial;
            try
            {
                core.PostWebMessageAsJson(message.ToJsonString());
            }
            catch (Exception)
            {
                Failed(T("error.openFailed"));
            }
        }
    }
}
