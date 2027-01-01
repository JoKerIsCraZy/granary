using Granary.Core.Artwork;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Granary.App.Controls;

// Artwork a card showed a moment ago is still decoded (Artwork.FindReady): a library opened again shows its posters sharp from
// its first frame, where each used to blur and fade in again at every visit.
public sealed partial class MediaCardView
{
    // The kept picture the card shows; null while it shows one decoded for it, or none.
    private ReadyPicture<BitmapImage>? _ready;

    private bool IsSized => _artWidth > 0 && _landscape == _sizedLandscape;

    // False when none is kept, or only one of another size. A card not measured yet takes it as it is (UpdateSize looks
    // again), and one that rushes past waits, as with any artwork: a kept picture still has to go back to the graphics card.
    private bool ShowReady()
    {
        if (_pictured?.SharpImageUrl is not { } url || ScrollMotion.IsFast
            || Artwork.FindReady(url, _landscape) is not { } ready || (IsSized && !ready.Serves(_artWidth)))
        {
            return false;
        }
        _ready = ready;
        ArtImage.OpacityTransition = null;
        // An image that is open already raises no ImageOpened for a second place.
        ArtImage.Source = ready.Picture;
        ArtImage.Opacity = 1;
        Placeholder.Visibility = Visibility.Collapsed;
        return true;
    }
}
