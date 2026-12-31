using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Overlays;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Settings;

/// <summary>An uploaded image to pick, or none of them (<see cref="Reference"/> null).</summary>
public sealed record BadgeImageChoice(string? Reference, string Name, Uri? Url)
{
    public bool HasPicture => Url is not null;
}

/// <summary>
/// A list to pick one of the server's images from, or none. An image the server no longer has keeps its place in the list
/// while it is picked, so it can be taken back.
/// </summary>
public sealed partial class BadgeImagePick(string label, string noneLabel, Action<string?> pick) : ObservableObject
{
    // Set while the list takes its images: a list given new items lets go of its pick first.
    private bool _showing;

    /// <summary>What the image is for, for screen readers.</summary>
    public string Label { get; } = label;

    [ObservableProperty]
    public partial IReadOnlyList<BadgeImageChoice> Choices { get; private set; } = [];

    [ObservableProperty]
    public partial BadgeImageChoice? Selected { get; set; }

    internal void Show(IReadOnlyCollection<OverlayImage> images, string? reference)
    {
        List<BadgeImageChoice> choices = [new(null, noneLabel, null), .. images.Select(image => new BadgeImageChoice(image.Ref, image.Name, image.Url))];
        if (reference is not null && choices.TrueForAll(choice => choice.Reference != reference))
        {
            choices.Add(new(reference, AppText.Get("web.settings.overlays.images.removed"), null));
        }
        _showing = true;
        try
        {
            bool relisted = !choices.SequenceEqual(Choices);
            if (relisted)
            {
                Choices = choices;
            }
            var selected = Choices.First(choice => choice.Reference == reference);
            if (!Equals(selected, Selected))
            {
                Selected = selected;
            }
            else if (relisted)
            {
                OnPropertyChanged(nameof(Selected));
            }
        }
        finally
        {
            _showing = false;
        }
    }

    partial void OnSelectedChanged(BadgeImageChoice? value)
    {
        if (!_showing && value is not null)
        {
            pick(value.Reference);
        }
    }
}

/// <summary>The image that stands for a badge while it says <see cref="Value"/>, and its way out.</summary>
public sealed partial class BadgeValueImageViewModel(string value, BadgeImagePick image, Action remove) : ObservableObject
{
    public string Value { get; } = value;

    public BadgeImagePick Image { get; } = image;

    public string RemoveLabel => AppText.Get("web.settings.overlays.images.removeFor", ("value", Value));

    [RelayCommand]
    private void Remove() => remove();
}

/// <summary>
/// The images of one badge, as the web's BadgeImagesControl.tsx: one in its icon's place, and one for a value in the whole
/// badge's place while it says that value ("2160p" as a 4K logo). An administrator uploads them on the server.
/// </summary>
public sealed partial class BadgeImagesViewModel : ObservableObject
{
    private readonly OverlayDef _def;
    private readonly Action<Func<OverlayItemConfig, OverlayItemConfig>> _save;
    private OverlayItemConfig? _item;
    private IReadOnlyCollection<OverlayImage> _images = [];
    private string? _newImage;

    internal BadgeImagesViewModel(OverlayDef def, string label, Action<Func<OverlayItemConfig, OverlayItemConfig>> save)
    {
        _def = def;
        _save = save;
        Icon = new BadgeImagePick(AppText.Get("web.settings.overlays.images.iconImageLabel", ("badge", label)),
            AppText.Get("web.settings.overlays.images.builtInIcon"), image => _save(item => item.WithImage(image)));
        NewImage = new BadgeImagePick(AppText.Get("web.settings.overlays.images.newValueImage"),
            AppText.Get("web.settings.overlays.images.pickImage"), image =>
            {
                _newImage = image;
                AddCommand.NotifyCanExecuteChanged();
            });
    }

    /// <summary>
    /// The server has images, or the badge still names one: one deleted since can be taken back here. Never on a server that
    /// stores none.
    /// </summary>
    [ObservableProperty]
    public partial bool IsShown { get; private set; }

    public BadgeImagePick Icon { get; }

    /// <summary>The badge says something an image can stand for.</summary>
    public bool TakesValues => _def.GetValueKey is not null;

    [ObservableProperty]
    public partial IReadOnlyList<BadgeValueImageViewModel> Values { get; private set; } = [];

    /// <summary>One badge takes as many images for values as the server stores.</summary>
    [ObservableProperty]
    public partial bool CanAddMore { get; private set; } = true;

    /// <summary>The value to add an image for, as the server writes it.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddCommand))]
    public partial string NewValue { get; set; } = "";

    /// <summary>
    /// The badge's usual values without an image yet, those that begin with what was typed (<see cref="Suggest"/>). Going
    /// through the list writes each into <see cref="NewValue"/>, so that alone leaves the list as it is.
    /// </summary>
    [ObservableProperty]
    public partial IReadOnlyList<string> Suggestions { get; private set; } = [];

    public BadgeImagePick NewImage { get; }

    private bool CanAdd => NewValue.Trim() is { Length: > 0 and <= CardOverlayPrefs.LongestValue } && _newImage is not null;

    /// <summary>Suggests values for what the viewer typed so far.</summary>
    public void Suggest(string typed)
    {
        typed = typed.Trim();
        List<string> suggestions = [.. (_def.ValueSuggestions ?? []).Where(value =>
            _item?.ValueImages?.ContainsKey(value) != true && value != typed && value.StartsWith(typed, StringComparison.OrdinalIgnoreCase))];
        if (!suggestions.SequenceEqual(Suggestions))
        {
            Suggestions = suggestions;
        }
    }

    [RelayCommand(CanExecute = nameof(CanAdd))]
    private void Add()
    {
        string value = NewValue.Trim();
        string? image = _newImage;
        _newImage = null;
        NewValue = "";
        NewImage.Show(_images, null);
        _save(item => item.WithValueImage(value, image));
    }

    internal void Show(OverlayItemConfig item, IReadOnlyCollection<OverlayImage> images, bool isSupported)
    {
        _item = item;
        _images = images;
        IsShown = isSupported && (images.Count > 0 || item.Image is not null || item.ValueImages is not null);
        Icon.Show(images, item.Image);
        if (_newImage is not null && images.All(image => image.Ref != _newImage))
        {
            _newImage = null;
            AddCommand.NotifyCanExecuteChanged();
        }
        NewImage.Show(images, _newImage);
        ShowValues(item.ValueImages);
        Suggest(NewValue);
    }

    // A value's row stays the same object while its image changes, so focus stays in its list.
    private void ShowValues(IReadOnlyDictionary<string, string>? values)
    {
        var shown = Values.ToDictionary(row => row.Value, StringComparer.Ordinal);
        var rows = (values ?? new Dictionary<string, string>()).Keys
            .Select(value => shown.GetValueOrDefault(value) ?? new BadgeValueImageViewModel(value,
                new BadgeImagePick(AppText.Get("web.settings.overlays.images.imageFor", ("value", value)), AppText.Get("web.settings.overlays.images.noImage"),
                    image => _save(item => item.WithValueImage(value, image))),
                () => _save(item => item.WithValueImage(value, null))))
            .ToList();
        foreach (var row in rows)
        {
            row.Image.Show(_images, values![row.Value]);
        }
        if (!rows.SequenceEqual(Values))
        {
            Values = rows;
        }
        CanAddMore = rows.Count < CardOverlayPrefs.MostValueImages;
    }
}
