using Granary.Core.Artwork;
using Granary.Core.LiveTv;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls.LiveTv;

/// <summary>
/// One of Live TV's pictures in an <see cref="Image"/>, as the web's <c>useRetriedImage</c>: a picture the server may still be
/// fetching itself is asked for again a few times, waiting longer each time; one it has not got is not asked for again by any
/// card for a while. An address that was only signed again is the same picture, and stays as it is.
/// </summary>
internal sealed class TvPicture
{
    private const int MostRemembered = 1000;
    private static readonly TimeSpan BrokenFor = TimeSpan.FromMinutes(10);
    private static readonly Dictionary<string, DateTimeOffset> Broken = new(StringComparer.Ordinal);

    // A width change of more than this part decodes the picture again.
    private const double RedecodeChange = 0.1;

    private readonly Image _image;
    private readonly Action _changed;
    private CancellationTokenSource? _loading;
    private string _key = "";
    private Uri? _url;
    private double _width;
    private int _tried;
    // Every try failed. The same picture may be shown again once that is long enough ago.
    private bool _gaveUp;
    // The address that failed for good: a picture of the library is asked for again only once its address was signed anew.
    private Uri? _failed;

    /// <param name="changed">Called when the picture shows, or no longer does.</param>
    public TvPicture(Image image, Action changed)
    {
        _image = image;
        _changed = changed;
        _image.ImageOpened += OnOpened;
        _image.ImageFailed += OnFailed;
    }

    /// <summary>The picture is in: what stands in for it can go.</summary>
    public bool IsShown { get; private set; }

    /// <summary>The address of the try that is shown, or under way; null for none.</summary>
    public Uri? TriedUrl => _url is { } url ? TvPictures.Again(url, _tried) : null;

    /// <summary>Shows the picture, decoded this many logical pixels wide; null takes the last one away.</summary>
    public void Show(Uri? url, double width)
    {
        string key = url is null ? "" : ArtworkCacheKey.From(url);
        if (key == _key && !_gaveUp && (_failed is null || _failed == url) && (key.Length == 0 || Math.Abs(width - _width) <= _width * RedecodeChange))
        {
            // The same picture, signed anew: the next try has the newer address.
            _url = url;
            return;
        }
        bool isAnother = key != _key;
        Stop();
        (_key, _url, _width, _tried, _gaveUp, _failed) = (key, url, width, 0, false, null);
        if (isAnother)
        {
            _image.Source = null;
            Tell(false);
        }
        if (url is null || width <= 0)
        {
            return;
        }
        if (IsBroken(key))
        {
            _gaveUp = true;
            return;
        }
        Load();
    }

    /// <summary>The view left the screen: a picture still on its way stops, and is asked for again when the view is back.</summary>
    public void Leave()
    {
        if (!IsShown && _key.Length > 0)
        {
            Stop();
            _key = "";
            _image.Source = null;
        }
    }

    private void Load()
    {
        _loading = new CancellationTokenSource();
        _image.Source = Artwork.Load(TvPictures.Again(_url!, _tried), (int)Math.Ceiling(_width), _loading.Token);
    }

    private void Stop()
    {
        _loading?.Cancel();
        _loading = null;
    }

    private void OnOpened(object sender, RoutedEventArgs e) => Tell(true);

    private void OnFailed(object sender, ExceptionRoutedEventArgs e)
    {
        if (_url is not { } url || _loading is not { } loading)
        {
            return;
        }
        _image.Source = null;
        Tell(false);
        if (TvPictures.MayComeLater(url) && _tried < TvPictures.Retries)
        {
            _ = LoadLaterAsync(TvPictures.RetryDelay(_tried), loading.Token);
            return;
        }
        if (TvPictures.MayComeLater(url))
        {
            _gaveUp = true;
            Remember(_key);
            return;
        }
        _failed = url;
    }

    // On the UI thread again after the wait; a view that left or shows another picture meanwhile has cancelled it.
    private async Task LoadLaterAsync(TimeSpan delay, CancellationToken token)
    {
        await Task.Delay(delay, token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        if (!token.IsCancellationRequested)
        {
            _tried++;
            Load();
        }
    }

    private void Tell(bool shown)
    {
        if (IsShown != shown)
        {
            IsShown = shown;
            _changed();
        }
    }

    private static bool IsBroken(string key) => Broken.TryGetValue(key, out var until) && until > DateTimeOffset.UtcNow;

    private static void Remember(string key)
    {
        if (Broken.Count >= MostRemembered)
        {
            Broken.Clear();
        }
        Broken[key] = DateTimeOffset.UtcNow + BrokenFor;
    }
}
