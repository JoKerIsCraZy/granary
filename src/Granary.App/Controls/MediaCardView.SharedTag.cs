using Microsoft.UI.Xaml;

namespace Granary.App.Controls;

// "Shared" under the lines of a collection the profile shares (MediaCard.SharedTag), as the web's Collections page. One of the
// caption's details, so the profile's "Title" and "Nothing" leave it out. Only a card that has one makes it.
public sealed partial class MediaCardView
{
    private void ShowSharedTag(string? tag)
    {
        bool shown = !string.IsNullOrEmpty(tag);
        if (shown && SharedTag is null)
        {
            FindName(nameof(SharedTag));
        }
        if (SharedTag is { } pill)
        {
            pill.Visibility = Visible(shown);
            SharedTagText.Text = tag ?? "";
        }
    }
}
