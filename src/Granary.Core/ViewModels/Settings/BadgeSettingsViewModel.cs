using System.ComponentModel;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Overlays;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Settings;

/// <summary>A badge style to pick, with the web's words for it; <see cref="Pick"/> takes <see cref="Id"/>.</summary>
public sealed record BadgeStyleChoice(OverlayPresetId Id, string Label, string Description, bool IsSelected, ICommand Pick);

/// <summary>A palette colour for a badge; <see cref="Pick"/> takes <see cref="Hex"/>.</summary>
public sealed record BadgeColorChoice(string Hex, string Label, bool IsSelected, ICommand Pick);

/// <summary>
/// Settings → Navigation &amp; Cards → Badges, as Silo's web has it (pages/settings/CardOverlaySettings.tsx): badges on or
/// off, their style and the profile's own changes to it, and per badge whether it shows, its place, colour, icon and images,
/// folded by category, the badges administrators made last. Every change saves to the profile at once
/// (<see cref="CardOverlaySettings"/>), so the web shows the same badges; Reset returns the profile to the server's.
/// </summary>
public sealed partial class BadgeSettingsViewModel : ObservableObject, IDisposable
{
    public static string ResetTitle => AppText.Get("web.settings.cardOverlay.resetBadgesConfirmTitle");

    public static string ResetText => AppText.Get("web.settings.cardOverlay.resetBadgesConfirmDescription");

    /// <summary>The question's button, and Reset's name for screen readers.</summary>
    public static string ResetLabel => AppText.Get("web.settings.cardOverlay.resetBadges");

    private static readonly OverlayCategory[] Categories =
        [OverlayCategory.Tech, OverlayCategory.Ratings, OverlayCategory.Metadata, OverlayCategory.Ribbons];

    private readonly CardOverlaySettings _settings;
    private readonly Dictionary<string, BadgeRowViewModel> _rows = new(StringComparer.Ordinal);
    private string _offeredKey = "";
    // The administrators' badges the rows are for, and their rows; another list gets new ones.
    private IReadOnlyList<CustomOverlayDef> _customDefs = [];
    private IReadOnlyList<BadgeRowViewModel> _customRows = [];

    public BadgeSettingsViewModel(CardOverlaySettings settings, UnstartedCountSetting? unstarted = null, TimeProvider? time = null)
    {
        _settings = settings;
        Look = new BadgeLookViewModel(settings, time ?? TimeProvider.System);
        _settings.PropertyChanged += OnSettingsChanged;
        _unstarted = unstarted;
        _unstarted?.PropertyChanged += OnUnstartedChanged;
        Show();
    }

    /// <summary>Badges on posters at all; the switch saves at once.</summary>
    public bool IsEnabled
    {
        get => _settings.IsEnabled;
        set => _ = _settings.SetEnabledAsync(value);
    }

    public bool CanEdit => _settings.CanEdit;

    /// <summary>The profile chose its own badges; Reset shows only then, as on the web.</summary>
    public bool HasOverride => _settings.HasOverride;

    [ObservableProperty]
    public partial IReadOnlyList<BadgeStyleChoice> Styles { get; private set; } = [];

    /// <summary>The profile's own changes to the style, under the styles.</summary>
    public BadgeLookViewModel Look { get; }

    /// <summary>The categories with at least one badge the server offers, then the administrators' own.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<BadgeGroupViewModel> Groups { get; private set; } = [];

    /// <summary>Reads the badges again, as the page opens: another device may have changed them.</summary>
    public Task LoadAsync() => Task.WhenAll(_settings.RefreshAsync(), _unstarted?.RefreshAsync() ?? Task.CompletedTask);

    [RelayCommand]
    private Task PickStyleAsync(OverlayPresetId preset)
    {
        _ = Look.SaveSizeAsync();
        return IsPicked(preset, _settings.Prefs) ? Task.CompletedTask : _settings.SetPrefsAsync(_settings.Prefs with { Preset = preset, StoredPreset = null });
    }

    // A style of the web's that Granary does not have is none of the tiles.
    private static bool IsPicked(OverlayPresetId preset, CardOverlayPrefs prefs) => prefs.StoredPreset is null && preset == prefs.Preset;

    /// <summary>Clears the profile's badge choices; the page asks first.</summary>
    [RelayCommand]
    private Task ResetAsync()
    {
        Look.DropSize();
        return _settings.ResetAsync();
    }

    /// <summary>Saves one badge's change on top of the badges as they are now.</summary>
    internal Task UpdateAsync(string id, Func<OverlayItemConfig, OverlayItemConfig> change)
    {
        _ = Look.SaveSizeAsync();
        var prefs = _settings.Prefs;
        var next = change(prefs.ItemOf(id));
        return next == prefs.ItemOf(id) ? Task.CompletedTask : _settings.SetPrefsAsync(prefs.With(id, next));
    }

    private Task UpdateCustomAsync(string id, Func<OverlayItemConfig, OverlayItemConfig> change)
    {
        _ = Look.SaveSizeAsync();
        return _settings.SetCustomAsync(id, change);
    }

    public void Dispose()
    {
        _ = Look.SaveSizeAsync();
        _settings.PropertyChanged -= OnSettingsChanged;
        _unstarted?.PropertyChanged -= OnUnstartedChanged;
    }

    private void OnSettingsChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(CardOverlaySettings.IsEnabled):
                OnPropertyChanged(nameof(IsEnabled));
                break;
            case nameof(CardOverlaySettings.CanEdit):
                OnPropertyChanged(nameof(CanEdit));
                break;
            case nameof(CardOverlaySettings.HasOverride):
                OnPropertyChanged(nameof(HasOverride));
                break;
            case nameof(CardOverlaySettings.Prefs) or nameof(CardOverlaySettings.ShownRatingSources) or nameof(CardOverlaySettings.SupportsStyles)
                or nameof(CardOverlaySettings.Images) or nameof(CardOverlaySettings.Custom) or nameof(CardOverlaySettings.OffersCustom):
                Show();
                break;
        }
    }

    // The rows stay the same objects while the badges change, so a row's open Adjust panel follows its badge.
    private void Show()
    {
        var prefs = _settings.Prefs;
        Styles = [.. OverlayPreset.All.Where(preset => _settings.SupportsStyles || preset.Id is not (OverlayPresetId.Plate or OverlayPresetId.Band)).Select(preset =>
            new BadgeStyleChoice(preset.Id, BadgeSettingsText.PresetLabel(preset.Id), BadgeSettingsText.PresetDescription(preset.Id),
                IsPicked(preset.Id, prefs), PickStyleCommand))];
        Look.Show(prefs);
        var images = _settings.Images;

        var offered = OverlayRegistry.All.Where(_settings.IsOffered).ToList();
        string offeredKey = string.Join(",", offered.Select(def => def.Id));
        bool prefersIcons = OverlayPreset.Of(prefs.Preset).PreferIcon;
        foreach (var def in offered)
        {
            if (!_rows.TryGetValue(def.Id, out var row))
            {
                _rows[def.Id] = row = new BadgeRowViewModel(def, BadgeSettingsText.Label(def.Id), BadgeSettingsText.Description(def.Id),
                    change => UpdateAsync(def.Id, change));
            }
            var item = prefs.ItemOf(def.Id);
            string? hint = item.Enabled && prefs.SuppressedBy(def.Id) is { } combined ? BadgeSettingsText.SuppressedHint(combined)
                : BadgeSettingsText.AvailabilityNote(def.Id);
            row.Show(item, hint, prefersIcons, images, _settings.SupportsStyles);
        }
        bool isRelisted = ShowCustom(images);
        if (offeredKey != _offeredKey || isRelisted)
        {
            _offeredKey = offeredKey;
            var opened = Groups.Where(group => group.IsExpanded).Select(group => group.Title).ToHashSet(StringComparer.Ordinal);
            Groups = [.. Categories
                .Select(category => new BadgeGroupViewModel(BadgeSettingsText.CategoryTitle(category), BadgeSettingsText.CategoryDescription(category),
                    [.. offered.Where(def => def.Category == category).Select(def => _rows[def.Id])]))
                .Append(new BadgeGroupViewModel(AppText.Get("web.settings.overlays.category.custom.title"), "", _customRows))
                .Where(group => group.Rows.Count > 0)];
            foreach (var group in Groups)
            {
                group.IsExpanded = opened.Contains(group.Title);
            }
        }
        foreach (var group in Groups)
        {
            group.Count();
        }
    }

    // The administrators' badges, in the server's order; true when they are other ones than before.
    private bool ShowCustom(IReadOnlyCollection<OverlayImage> images)
    {
        var defs = _settings.OffersCustom ? _settings.Custom.Definitions : [];
        bool isRelisted = !defs.SequenceEqual(_customDefs, ReferenceEqualityComparer.Instance);
        if (isRelisted)
        {
            _customDefs = defs;
            _customRows = [.. defs.Select(def => new BadgeRowViewModel(
                new OverlayDef(def.Id, OverlayCategory.Ribbons, def.Name, def.Description ?? "", def.Item.Position, def.Item.Enabled, _ => null, GetValueKey: _ => null),
                def.Name, def.Description ?? "", change => UpdateCustomAsync(def.Id, change)))];
        }
        foreach (var (def, row) in _customDefs.Zip(_customRows))
        {
            row.Show(_settings.Custom.ItemOf(def), hint: null, prefersIcon: false, images, _settings.SupportsStyles);
        }
        return isRelisted;
    }
}

/// <summary>One category of badges, folded; its header says how many are on.</summary>
public sealed partial class BadgeGroupViewModel(string title, string description, IReadOnlyList<BadgeRowViewModel> rows) : ObservableObject
{
    public string Title { get; } = title;

    public string Description { get; } = description;

    public IReadOnlyList<BadgeRowViewModel> Rows { get; } = rows;

    /// <summary>"None on", or "2 of 5 on".</summary>
    [ObservableProperty]
    public partial string OnText { get; private set; } = "";

    /// <summary>The category is open; all start folded, as on the web.</summary>
    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    [RelayCommand]
    private void Toggle() => IsExpanded = !IsExpanded;

    internal void Count()
    {
        int on = Rows.Count(row => row.IsEnabled);
        OnText = on == 0
            ? AppText.Get("web.settings.cardOverlay.noneOn")
            : AppText.Get("web.settings.cardOverlay.someOn", ("on", on), ("total", Rows.Count));
    }
}

/// <summary>A badge's switch, and behind Adjust its place, colour, icon and images.</summary>
public sealed partial class BadgeRowViewModel : ObservableObject
{
    /// <summary>The web's badge colours (lib/overlays/presets.ts, ACCENT_PALETTE), named by <see cref="BadgeSettingsText.ColorName"/>.</summary>
    public static readonly IReadOnlyList<string> Palette =
    [
        "#f5c518", "#fa320a", "#f97316", "#f59e0b", "#10b981", "#06b6d4", "#3b82f6", "#6366f1", "#8b5cf6", "#ec4899", "#64748b", "#ffffff",
    ];

    private readonly OverlayDef _def;
    private readonly Func<Func<OverlayItemConfig, OverlayItemConfig>, Task> _update;
    // Set while the row shows the saved badges, so showing them saves nothing.
    private bool _showing;

    /// <param name="update">Saves a change on top of the badge as it is now.</param>
    internal BadgeRowViewModel(OverlayDef def, string label, string description, Func<Func<OverlayItemConfig, OverlayItemConfig>, Task> update)
    {
        _def = def;
        _update = update;
        Label = label;
        Description = description;
        Images = new BadgeImagesViewModel(def, label, change => _ = update(change));
    }

    public string Id => _def.Id;

    public string Label { get; }

    /// <summary>What the badge says; empty for an administrator's without a description.</summary>
    public string Description { get; }

    public bool CanShowIcon => _def.IconCapable;

    [ObservableProperty]
    public partial bool IsEnabled { get; set; }

    [ObservableProperty]
    public partial bool ShowIcon { get; set; }

    /// <summary>Why the badge may not show: a combined badge hides it, or its data is not there yet.</summary>
    [ObservableProperty]
    public partial string? Hint { get; private set; }

    /// <summary>The badge's place; the five flags light the place picker's buttons.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTopLeft), nameof(IsLeftEdge), nameof(IsRightEdge), nameof(IsBottomLeft), nameof(IsBottomRight))]
    public partial OverlayPosition Position { get; private set; }

    public bool IsTopLeft => Position == OverlayPosition.TopLeft;

    public bool IsLeftEdge => Position == OverlayPosition.LeftEdge;

    public bool IsRightEdge => Position == OverlayPosition.RightEdge;

    public bool IsBottomLeft => Position == OverlayPosition.BottomLeft;

    public bool IsBottomRight => Position == OverlayPosition.BottomRight;

    /// <summary>The server stores the poster's two sides as places; an older one would put the badge in a corner.</summary>
    [ObservableProperty]
    public partial bool OffersSides { get; private set; }

    /// <summary>The images uploaded for badges, on this one.</summary>
    public BadgeImagesViewModel Images { get; }

    [ObservableProperty]
    public partial IReadOnlyList<BadgeColorChoice> Swatches { get; private set; } = [];

    /// <summary>The badge has no colour of its own choosing: the style's, or the badge's own default.</summary>
    [ObservableProperty]
    public partial bool IsDefaultColor { get; private set; }

    /// <summary>Moves the badge to a place, named as <see cref="OverlayPosition"/> ("TopLeft"); the picker's buttons pass it as text.</summary>
    [RelayCommand]
    private Task PickPlaceAsync(string place) =>
        Enum.TryParse<OverlayPosition>(place, out var position) && Enum.IsDefined(position)
            ? _update(item => item with { Position = position, StoredPosition = null })
            : Task.CompletedTask;

    /// <summary>Picks a palette colour; null goes back to the default.</summary>
    [RelayCommand]
    private Task PickColorAsync(string? hex) => _update(item => item with { AccentColor = hex });

    internal void Show(OverlayItemConfig item, string? hint, bool prefersIcon, IReadOnlyCollection<OverlayImage> images, bool supportsStyles)
    {
        _showing = true;
        try
        {
            IsEnabled = item.Enabled;
            ShowIcon = _def.IconCapable && (item.ShowIcon ?? prefersIcon);
        }
        finally
        {
            _showing = false;
        }
        Hint = hint;
        Position = item.Position;
        string? color = item.AccentColor?.ToLowerInvariant();
        Swatches = [.. Palette.Select(hex => new BadgeColorChoice(hex, BadgeSettingsText.ColorName(hex), hex == color, PickColorCommand))];
        IsDefaultColor = color is null;
        OffersSides = supportsStyles;
        Images.Show(item, images, supportsStyles);
    }

    partial void OnIsEnabledChanged(bool value)
    {
        if (!_showing)
        {
            _ = _update(item => item with { Enabled = value });
        }
    }

    partial void OnShowIconChanged(bool value)
    {
        if (!_showing)
        {
            _ = _update(item => item with { ShowIcon = value });
        }
    }
}
