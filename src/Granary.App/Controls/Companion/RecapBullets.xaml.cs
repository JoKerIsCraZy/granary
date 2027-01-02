using Granary.Core.Texts;
using Granary.Core.ViewModels.Player.Companion;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Controls.Companion;

/// <summary>The points of a recap. They are the AI's words, and show as text, never as markup.</summary>
public sealed partial class RecapBullets : UserControl
{
    public static readonly DependencyProperty BulletsProperty = DependencyProperty.Register(nameof(Bullets),
        typeof(IReadOnlyList<RecapBulletRow>), typeof(RecapBullets), new PropertyMetadata(null));

    public RecapBullets() => InitializeComponent();

    public IReadOnlyList<RecapBulletRow>? Bullets
    {
        get => (IReadOnlyList<RecapBulletRow>?)GetValue(BulletsProperty);
        set => SetValue(BulletsProperty, value);
    }

    public static Visibility Hides(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    public static string NameOf(string text, string label) => label.Length == 0 ? text : $"{text}, {label}";

    public static string DescribedNameOf(string text, string label) =>
        NameOf($"{text}, {AppText.Get("web.player.companion.bullet.episodeDescription")}", label);
}
