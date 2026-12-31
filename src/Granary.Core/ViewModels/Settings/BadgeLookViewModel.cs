using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Overlays;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Settings;

/// <summary>A colour to pick for every badge, "#RRGGBB" or "#RRGGBBAA"; <see cref="Choice"/> names and saves it.</summary>
public sealed record BadgeLookSwatch(string Hex, SettingsChoice Choice);

/// <summary>
/// The profile's own look on top of the badge style, as the web's OverlayLookControls.tsx: size, shape, weight, letters,
/// shadow, colours and border. "Style default" takes a change back, so the style as designed is never far. Offered only
/// where the server stores it.
/// </summary>
public sealed partial class BadgeLookViewModel : ObservableObject
{
    /// <summary>How long the size rests before it is saved: a drag saves once, as the web's slider does when it is let go.</summary>
    public static readonly TimeSpan SizeSettles = TimeSpan.FromMilliseconds(400);

    // A size this close to 1 is the style's own.
    private const double SameSize = 0.001;

    private const string SubtleBorder = "#FFFFFF26";
    private const string StrongBorder = "#FFFFFFB3";

    private readonly CardOverlaySettings _settings;
    private readonly TimeProvider _time;
    private readonly List<(SettingsChoice Choice, Func<OverlayStyle, bool> IsOn)> _choices = [];
    // Set while the look shows the saved badges, so showing them saves nothing.
    private bool _showing;
    // Whose size waits to be saved; null while none does.
    private (string? ServerId, string? ProfileId)? _sizeFor;
    private int _sizeChanges;

    internal BadgeLookViewModel(CardOverlaySettings settings, TimeProvider time)
    {
        _settings = settings;
        _time = time;
        Shapes =
        [
            Default(style => style.Shape is null, style => style with { Shape = null }),
            Choice(() => AppText.Get("web.settings.overlays.look.shape.pill"), style => style.Shape == OverlayShape.Pill, style => style with { Shape = OverlayShape.Pill }),
            Choice(() => AppText.Get("web.settings.overlays.look.shape.rounded"), style => style.Shape == OverlayShape.Rounded, style => style with { Shape = OverlayShape.Rounded }),
            Choice(() => AppText.Get("web.settings.overlays.look.shape.square"), style => style.Shape == OverlayShape.Square, style => style with { Shape = OverlayShape.Square }),
        ];
        Weights =
        [
            Default(style => style.FontWeight is null, style => style with { FontWeight = null }),
            Choice(() => AppText.Get("web.settings.overlays.look.weight.regular"), style => style.FontWeight == OverlayFontWeight.Regular,
                style => style with { FontWeight = OverlayFontWeight.Regular }),
            Choice(() => AppText.Get("web.settings.overlays.look.weight.semibold"), style => style.FontWeight == OverlayFontWeight.Semibold,
                style => style with { FontWeight = OverlayFontWeight.Semibold }),
            Choice(() => AppText.Get("web.settings.overlays.look.weight.extrabold"), style => style.FontWeight == OverlayFontWeight.Extrabold,
                style => style with { FontWeight = OverlayFontWeight.Extrabold }),
        ];
        Letters =
        [
            Default(style => style.Uppercase is null, style => style with { Uppercase = null }),
            Choice(() => AppText.Get("web.settings.overlays.look.letters.capitals"), style => style.Uppercase == true, style => style with { Uppercase = true }),
            Choice(() => AppText.Get("web.settings.overlays.look.letters.asWritten"), style => style.Uppercase == false, style => style with { Uppercase = false }),
        ];
        Shadows =
        [
            Default(style => style.Shadow is null, style => style with { Shadow = null }),
            Choice(() => AppText.Get("web.settings.overlays.look.shadow.on"), style => style.Shadow == true, style => style with { Shadow = true }),
            Choice(() => AppText.Get("web.settings.overlays.look.shadow.off"), style => style.Shadow == false, style => style with { Shadow = false }),
        ];
        Borders =
        [
            Default(style => BorderOf(style) == Border.Preset, style => style with { BorderColor = null, BorderWidth = null }),
            Choice(() => AppText.Get("web.settings.overlays.look.border.none"), style => BorderOf(style) == Border.None, style => style with { BorderColor = null, BorderWidth = 0 }),
            Choice(() => AppText.Get("web.settings.overlays.look.border.subtle"), style => BorderOf(style) == Border.Subtle, style => style with { BorderColor = SubtleBorder, BorderWidth = 1 }),
            Choice(() => AppText.Get("web.settings.overlays.look.border.strong"), style => BorderOf(style) == Border.Strong, style => style with { BorderColor = StrongBorder, BorderWidth = 2 }),
        ];
        DefaultFill = Default(style => style.Background is null, style => style with { Background = null });
        Fills =
        [
            Fill("#000000B3", () => AppText.Get("web.settings.overlays.look.fill.dark")),
            Fill("#0F172ACC", () => AppText.Get("web.settings.overlays.look.fill.slate")),
            Fill("#000000FF", () => AppText.Get("web.settings.overlays.look.fill.black")),
            Fill("#FFFFFFE6", () => AppText.Get("web.settings.overlays.look.fill.light")),
            Fill("#00000000", () => AppText.Get("web.settings.overlays.look.fill.none")),
        ];
        DefaultText = Default(style => style.TextColor is null, style => style with { TextColor = null });
        TextColors =
        [
            TextColor("#FFFFFF", () => AppText.Get("web.settings.overlays.look.textColor.white")),
            TextColor("#000000", () => AppText.Get("web.settings.overlays.look.textColor.black")),
            TextColor("#F5C518", () => AppText.Get("web.settings.overlays.look.textColor.gold")),
            TextColor("#CBD5E1", () => AppText.Get("web.settings.overlays.look.textColor.silver")),
        ];
    }

    private enum Border
    {
        Preset,
        None,
        Subtle,
        Strong,
    }

    public static double LeastSize => OverlayStyle.LeastSize;

    public static double MostSize => OverlayStyle.MostSize;

    /// <summary>The server stores a look of the profile's own; an older one is offered the styles alone.</summary>
    [ObservableProperty]
    public partial bool IsSupported { get; private set; }

    /// <summary>The badges' size, 1 for the style's own; saved once it rests.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SizeText))]
    public partial double Size { get; set; } = 1;

    /// <summary>"115%".</summary>
    public string SizeText => string.Create(CultureInfo.InvariantCulture, $"{Math.Round(Size * 100)}%");

    /// <summary>The choices of each row; the same objects while the look changes, so focus stays on the one picked.</summary>
    public IReadOnlyList<SettingsChoice> Shapes { get; }

    public IReadOnlyList<SettingsChoice> Weights { get; }

    public IReadOnlyList<SettingsChoice> Letters { get; }

    public IReadOnlyList<SettingsChoice> Shadows { get; }

    public IReadOnlyList<SettingsChoice> Borders { get; }

    public SettingsChoice DefaultFill { get; }

    public IReadOnlyList<BadgeLookSwatch> Fills { get; }

    public SettingsChoice DefaultText { get; }

    public IReadOnlyList<BadgeLookSwatch> TextColors { get; }

    /// <summary>The profile changed something of the style; Reset takes all of it back.</summary>
    [ObservableProperty]
    public partial bool HasChanges { get; private set; }

    /// <summary>The size's wait and save, for tests.</summary>
    internal Task Settling { get; private set; } = Task.CompletedTask;

    [RelayCommand]
    private Task ResetAsync()
    {
        _sizeFor = null;
        return _settings.SetPrefsAsync(_settings.Prefs.WithoutStyle());
    }

    internal void Show(CardOverlayPrefs prefs)
    {
        if (_sizeFor is { } owner && owner != _settings.Owner)
        {
            _sizeFor = null;
        }
        var style = prefs.Style ?? OverlayStyle.None;
        IsSupported = _settings.SupportsStyles;
        HasChanges = prefs.Style is not null;
        foreach (var (choice, isOn) in _choices)
        {
            choice.IsSelected = isOn(style);
        }
        if (_sizeFor is null)
        {
            _showing = true;
            Size = style.Size ?? 1;
            _showing = false;
        }
    }

    /// <summary>Saves a size that still waits, before another change is made on top of the badges and as the page closes.</summary>
    internal Task SaveSizeAsync() => _sizeFor is null ? Task.CompletedTask : ChangeAsync(style => style);

    /// <summary>Forgets a size that still waits, before the profile's badges are reset.</summary>
    internal void DropSize()
    {
        _sizeFor = null;
        Show(_settings.Prefs);
    }

    partial void OnSizeChanged(double value)
    {
        if (!_showing)
        {
            _sizeFor = _settings.Owner;
            Settling = SettleAsync(++_sizeChanges);
        }
    }

    private async Task SettleAsync(int change)
    {
        await Task.Delay(SizeSettles, _time);
        if (change == _sizeChanges)
        {
            await SaveSizeAsync();
        }
    }

    private Task ChangeAsync(Func<OverlayStyle, OverlayStyle> change)
    {
        // A size waiting for its save goes with it, unless it was another profile's.
        double? size = _sizeFor is { } owner && owner == _settings.Owner ? Size : null;
        _sizeFor = null;
        var prefs = _settings.Prefs;
        var next = prefs.WithStyle(style => change(size is { } own ? style with { Size = Math.Abs(own - 1) < SameSize ? null : Math.Round(own, 2) } : style));
        return ReferenceEquals(next, prefs) ? Task.CompletedTask : _settings.SetPrefsAsync(next);
    }

    // As the web's borderChoiceOf.
    private static Border BorderOf(OverlayStyle style) =>
        style.BorderWidth is null && style.BorderColor is null ? Border.Preset
        : style.BorderWidth == 0 ? Border.None
        : style.BorderWidth >= 2 ? Border.Strong
        : Border.Subtle;

    private SettingsChoice Default(Func<OverlayStyle, bool> isOn, Func<OverlayStyle, OverlayStyle> pick) =>
        Choice(() => AppText.Get("web.settings.overlays.look.styleDefault"), isOn, pick);

    private SettingsChoice Choice(Func<string> label, Func<OverlayStyle, bool> isOn, Func<OverlayStyle, OverlayStyle> pick)
    {
        var choice = new SettingsChoice(label, () => ChangeAsync(pick));
        _choices.Add((choice, isOn));
        return choice;
    }

    private BadgeLookSwatch Fill(string hex, Func<string> label) => new(hex, Choice(label,
        style => string.Equals(style.Background, hex, StringComparison.OrdinalIgnoreCase), style => style with { Background = hex }));

    private BadgeLookSwatch TextColor(string hex, Func<string> label) => new(hex, Choice(label,
        style => string.Equals(style.TextColor, hex, StringComparison.OrdinalIgnoreCase), style => style with { TextColor = hex }));
}
