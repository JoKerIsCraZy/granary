using Granary.Core.ViewModels.Cards;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Controls;

// The page's own title among its siblings. An episode in its season's row as the web's EpisodeCard.tsx: a 2 px accent ring 2 px
// outside the artwork, and its title in the accent. A movie in its box set's row (MediaCard.IsCurrent) as the web's
// MovieBoxSetRow: a light ring and "This film" at the poster's foot. Only that card makes them; a recycled card changes the
// mark only when it changes.
public sealed partial class MediaCardView
{
    // This film's pill: the web's place (its 19 px with its top 32 px above the foot, inside the two rings' pixels), and its
    // gap above the bottom badges when the card shows any.
    private const double ThisFilmFoot = 11;
    private const double ThisFilmGap = 4;

    // How the card is marked as its page's own title.
    private CurrentMark _mark;
    private bool _isCurrentEpisode;
    // The artwork's own hairline, kept when the first mark colours it.
    private Brush? _artBorder;

    /// <summary>The episode its page shows or would play, marked among its season's.</summary>
    public bool IsCurrentEpisode
    {
        get => _isCurrentEpisode;
        set
        {
            if (_isCurrentEpisode == value)
            {
                return;
            }
            _isCurrentEpisode = value;
            if (value && CurrentRing is null)
            {
                FindName(nameof(CurrentRing));
            }
            CurrentRing?.Visibility = Visible(value);
            if (value)
            {
                TitleText.Foreground = Brush("SiloPrimaryBrush");
            }
            else
            {
                TitleText.ClearValue(TextBlock.ForegroundProperty);
            }
        }
    }

    // The ring is the hairline in the mark's colour, with the pixel inside it the mark's own; a brush changes no layout.
    private void ShowMark(MediaCard? card)
    {
        var mark = card?.CurrentMark ?? CurrentMark.None;
        if (mark != _mark)
        {
            _mark = mark;
            _artBorder ??= Art.BorderBrush;
            if (mark == CurrentMark.ThisFilm && ThisFilm is null)
            {
                FindName(nameof(ThisFilm));
                ThisFilmLabel.Text = ThisFilmText;
                // The bottom badges' height is known only once they are laid out.
                BottomBadges.SizeChanged += (_, _) => PlaceThisFilm();
            }
            Art.BorderBrush = mark == CurrentMark.ThisFilm ? Brush("SiloThisFilmRingBrush") : _artBorder;
            ThisFilm?.Visibility = Visible(mark == CurrentMark.ThisFilm);
        }
        PlaceThisFilm();
    }

    // A departure from the web: its MovieBoxSetRow puts the pill's top 2rem above the poster's foot, which is where Granary's
    // bottom badges sit (the profile's IMDb rating, say), and over them the card read "IMDB. THIS FILM". So while the card
    // shows bottom badges, the pill stands just above them; without any, at the web's place.
    private void PlaceThisFilm()
    {
        if (_mark != CurrentMark.ThisFilm || ThisFilmPill is null)
        {
            return;
        }
        bool hasBottomBadges = _cornerViews[2].Count + _cornerViews[3].Count > 0;
        // The badges' top above the art's inner foot, less the ring's pixel the pill sits inside of.
        double overBadges = BottomBadges.Margin.Bottom + BottomBadges.ActualHeight * BottomScale.ScaleY + ThisFilmGap
            - ThisFilm!.BorderThickness.Bottom;
        double bottom = hasBottomBadges ? Math.Max(ThisFilmFoot, overBadges) : ThisFilmFoot;
        if (ThisFilmPill.Margin.Bottom != bottom)
        {
            ThisFilmPill.Margin = new Thickness(0, 0, 0, bottom);
        }
    }
}
