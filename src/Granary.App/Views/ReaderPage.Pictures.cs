using Granary.Core.Reader;
using Granary.Core.Texts;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Data.Pdf;
using Windows.Storage.Streams;

namespace Granary.App.Views;

public sealed partial class ReaderPage
{
    private IRandomAccessStream? _pdfSource;
    private PdfDocument? _pdf;
    private int _drawing;

    private void OnViewportSize(object sender, SizeChangedEventArgs e)
    {
        if (Sheet is null)
        {
            return;
        }
        SizePicture();
        PositionRuler();
    }

    private void SizePicture()
    {
        var inset = 2 * _vm.Settings.Margin;
        Sheet.Width = Math.Max(1, Viewport.ActualWidth - inset);
        Sheet.Height = Math.Max(1, Viewport.ActualHeight - inset);
        Sheet.HorizontalAlignment = HorizontalAlignment.Center;
        Sheet.VerticalAlignment = VerticalAlignment.Center;
    }

    private async Task StartPicturesAsync(ReaderBook book, CancellationToken ct)
    {
        if (book.Format == "pdf")
        {
            var source = book.OpenStream().AsRandomAccessStream();
            _pdfSource = source;
            var document = await PdfDocument.LoadFromStreamAsync(source);
            if (ct.IsCancellationRequested)
            {
                return;
            }
            _pdf = document;
            _pages = checked((int)document.PageCount);
        }
        else
        {
            _pages = book.PageCount;
        }
        if (_pages <= 0)
        {
            throw new InvalidDataException();
        }
        Picture.Visibility = Visibility.Visible;
        var fraction = ReadingPlace.Restore(_vm.Location, _vm.Progress, _pages);
        await PictureAsync(Math.Clamp((int)Math.Round(fraction * _pages, 7), 0, _pages - 1), move: false);
    }

    private async Task PictureAsync(int index, bool move)
    {
        if (_render is null || _vm.Book is not { IsText: false } book || index < 0 || index >= _pages)
        {
            return;
        }
        int drawing = ++_drawing;
        // Consecutive turns build on the latest request. A bookmark belongs to the last image actually drawn.
        _requestedPage = index;
        var ct = _render.Token;
        try
        {
            var bitmap = new BitmapImage();
            if (_pdf is { } document)
            {
                using var page = document.GetPage((uint)index);
                using var image = new InMemoryRandomAccessStream();
                var size = page.Size;
                double scale = Math.Min(3, 3600 / Math.Max(1, Math.Max(size.Width, size.Height)));
                await page.RenderToStreamAsync(image, new PdfPageRenderOptions
                {
                    DestinationWidth = Math.Max(1, (uint)(size.Width * scale)),
                    DestinationHeight = Math.Max(1, (uint)(size.Height * scale)),
                });
                if (ct.IsCancellationRequested || drawing != _drawing)
                {
                    return;
                }
                image.Seek(0);
                await bitmap.SetSourceAsync(image);
            }
            else
            {
                byte[] bytes = await Task.Run(() => book.PageImage(index, ct), ct);
                if (ct.IsCancellationRequested || drawing != _drawing)
                {
                    return;
                }
                using var image = new MemoryStream(bytes, writable: false).AsRandomAccessStream();
                bitmap.DecodePixelHeight = 3200;
                await bitmap.SetSourceAsync(image);
            }
            if (ct.IsCancellationRequested || drawing != _drawing)
            {
                return;
            }
            Sheet.Source = bitmap;
            _displayedPage = index;
            UpdatePageNumber();
            Picture.ChangeView(0, 0, 1, disableAnimation: true);
            Message.Text = "";
            FileFormat.Text = $"{book.Format.ToUpperInvariant()}  ·  {AppText.Number(index + 1)} / {AppText.Number(_pages)}";
            Previous.IsEnabled = index > 0;
            Next.IsEnabled = index + 1 < _pages;
            Ready();
            if (move)
            {
                _vm.Move((index + 1d) / _pages, index + 1);
            }
        }
        catch (Exception)
        {
            if (!ct.IsCancellationRequested && drawing == _drawing)
            {
                _requestedPage = _displayedPage;
                UpdatePageNumber();
                Failed(T("error.unsupportedOrCorrupted"));
            }
        }
    }

    private void ClosePictures()
    {
        ++_drawing;
        Sheet.Source = null;
        Picture.Visibility = Visibility.Collapsed;
        _pdf = null;
        _pdfSource?.Dispose();
        _pdfSource = null;
        Previous.IsEnabled = Next.IsEnabled = true;
    }
}
