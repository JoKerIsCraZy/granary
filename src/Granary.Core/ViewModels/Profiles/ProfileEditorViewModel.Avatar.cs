using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api;
using Granary.Core.Api.Profiles;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Settings;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.Profiles;

// The picture: a preset, the profile's own uploaded image, or a new image, as the web's editor keeps them apart.
public sealed partial class ProfileEditorViewModel
{
    private string _pictureName = "";

    // The picture went through on a save whose update then did not: the next save leaves it as it is.
    private bool _pictureSaved;

    private void PictureSaved()
    {
        _pictureSaved = true;
        NewPicture = null;
        RemoveUploadedPicture = false;
    }

    // A preset was picked or put back: only then does a save send the avatar, as the web's avatarChanged.
    private bool _presetChanged;

    private IReadOnlyList<ProfileAvatarCategory> _categories = [];

    /// <summary>The preset pictures show: the server takes them (<c>farm_avatars_supported</c>), and which there are is known.</summary>
    public bool ShowsPresets => Categories.Count > 0;

    /// <summary>The server's categories, such as Animals and Farmers; none until <see cref="LoadPresetsAsync"/> read them.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsPresets))]
    public partial IReadOnlyList<SettingChoice> Categories { get; private set; } = [];

    /// <summary>The category whose pictures show; null while there are none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Presets), nameof(CategoryLabel))]
    public partial SettingChoice? ActiveCategory { get; set; }

    public string CategoryLabel => ActiveCategory?.Label ?? "";

    /// <summary>The pictures of <see cref="ActiveCategory"/>.</summary>
    public IReadOnlyList<ProfileAvatarPreset> Presets => _categories.FirstOrDefault(category => category.Id == ActiveCategory?.Value)?.Presets ?? [];

    /// <summary>The preset chosen; null for none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Preview), nameof(PreviewLine))]
    public partial ProfileAvatarPreset? SelectedPreset { get; private set; }

    /// <summary>The profile's uploaded picture is to go (another picture, or Delete image, was chosen).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Preview), nameof(PreviewLine), nameof(HasUploadedPicture), nameof(ShowsPresetsHint))]
    public partial bool RemoveUploadedPicture { get; private set; }

    /// <summary>An image chosen from a file, to upload after the save; null for none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewLine), nameof(HasNewPicture), nameof(ShowsPresetsHint))]
    public partial byte[]? NewPicture { get; private set; }

    public bool HasNewPicture => NewPicture is not null;

    [ObservableProperty]
    public partial string PictureError { get; private set; } = "";

    /// <summary>Custom upload shows: the server keeps uploads.</summary>
    public bool ShowsUpload => _target.Household.AvatarUploadEnabled;

    /// <summary>"Custom uploads are unavailable" shows in its place.</summary>
    public bool ShowsUploadUnavailable => !ShowsUpload;

    /// <summary>The profile's uploaded picture, while it stays.</summary>
    public bool HasUploadedPicture => UploadedPicture is not null && !RemoveUploadedPicture;

    private Uri? UploadedPicture => Profile is { AvatarSource: "upload", AvatarUrl: { } url } ? ProfileItemViewModel.ResolveAvatarUrl(url, _target.Server) : null;

    /// <summary>"Select an avatar or leave it blank to show initials." shows: no image of its own is the picture.</summary>
    public bool ShowsPresetsHint => !HasUploadedPicture && !HasNewPicture;

    // A preset that is none of those offered (an older server's own drawing), or any before they are read, while it stays:
    // drawn as the profile's picture is everywhere else, so not at all when its address is not on the server's origin.
    private AvatarImage? StoredPreset => !_presetChanged && SelectedPreset is null && Profile is { AvatarSource: "preset" } profile
        ? ProfileItemViewModel.From(profile, _target.Server).Avatar : null;

    /// <summary>The preview's picture, a new image aside (the view draws that from <see cref="NewPicture"/>); null shows the initial.</summary>
    public AvatarImage? Preview => SelectedPreset is { } preset ? new AvatarImage(preset.PreviewUrl, false)
        : HasUploadedPicture ? new AvatarImage(UploadedPicture!, false)
        : StoredPreset;

    /// <summary>The preview's name: the typed one, else "Preview".</summary>
    public string PreviewName => Name.Trim().Length > 0 ? Name.Trim() : AppText.Get("web.profiles.editor.preview");

    public string PreviewInitial => ProfileItemViewModel.InitialsOf(Name.Trim().Length > 0 ? Name : Profile?.Name ?? "?") is { Length: > 0 } initial
        ? initial[..1] : "?";

    /// <summary>
    /// What the preview shows: Custom upload selected, the preset's name, Custom upload, Profile avatar for a stored preset
    /// without a name here, or Initials fallback.
    /// </summary>
    public string PreviewLine => NewPicture is not null ? AppText.Get("web.profiles.editor.customUploadSelected")
        : SelectedPreset is { } preset ? preset.Label
        : HasUploadedPicture ? AppText.Get("web.profiles.editor.customUpload")
        : StoredPreset is not null ? AppText.Get("web.profiles.editor.avatarAlt")
        : AppText.Get("web.profiles.editor.initialsFallback");

    /// <summary>
    /// Reads the preset pictures from the server, in the app's language, where it takes them. A server from before the list,
    /// or one that cannot give it now, offers Silo's first forty. Nothing shows until then, as on the web.
    /// </summary>
    public async Task LoadPresetsAsync(CancellationToken cancellationToken = default)
    {
        if (!_target.Household.FarmAvatarsSupported)
        {
            return;
        }
        IReadOnlyList<ProfileAvatarCategory> categories;
        try
        {
            categories = ProfileAvatarPresets.From(
                await _profiles.GetAvatarCatalogAsync(_target.Server, AppText.Language.Tag, _target.Manager, cancellationToken), _target.Server);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The editor closed.
            return;
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex))
        {
            if (ex is not SiloApiException { Status: 404 })
            {
                _logger.LogWarning("The profile editor could not read the preset pictures: {Failure}", ApiFailureText.Describe(ex));
            }
            categories = ProfileAvatarPresets.Bundled(_target.Server);
        }
        ShowPresets(categories);
    }

    // The stored preset with its category on show, else the first category, as the web's editor opens.
    private void ShowPresets(IReadOnlyList<ProfileAvatarCategory> categories)
    {
        _categories = categories;
        if (!_presetChanged)
        {
            SelectedPreset = ProfileAvatarPresets.Resolve(Profile?.Avatar, categories);
        }
        var category = SelectedPreset is { } picked ? categories.First(c => c.Presets.Contains(picked)) : categories[0];
        Categories = [.. categories.Select(c => new SettingChoice(c.Id, c.Label))];
        ActiveCategory = Categories.First(choice => choice.Value == category.Id);
    }

    /// <summary>Picks a preset, or puts it back when it was picked; either way an uploaded picture goes, as on the web.</summary>
    public void SelectPreset(ProfileAvatarPreset? preset)
    {
        // A save on its way has its picture already: a pick made now would show and not be saved.
        if (preset is null || IsSaving)
        {
            return;
        }
        // An image chosen from a file gives way to the preset, which is then picked even when it was the stored one (the
        // web's selectPreset).
        bool hadNewPicture = NewPicture is not null;
        NewPicture = null;
        PictureError = "";
        _pictureSaved = false;
        _presetChanged = true;
        RemoveUploadedPicture = true;
        SelectedPreset = !hadNewPicture && SelectedPreset?.Id == preset.Id ? null : preset;
    }

    /// <summary>
    /// Takes an image from a file to upload with the save. One the server would refuse (too large, not a JPEG, PNG or WebP)
    /// is not kept, and the editor says why.
    /// </summary>
    public bool ChoosePicture(byte[] image, string fileName)
    {
        ArgumentNullException.ThrowIfNull(image);
        try
        {
            AvatarUpload.Check(image);
        }
        catch (AvatarRejectedException ex)
        {
            RejectPicture(ex.Problem);
            return false;
        }
        PictureError = "";
        _pictureName = string.IsNullOrWhiteSpace(fileName) ? "avatar" : Path.GetFileName(fileName);
        // A picture saved before stays recorded: a new image staged and then removed again leaves it as it is.
        NewPicture = image;
        RemoveUploadedPicture = true;
        return true;
    }

    /// <summary>Says why a file was not taken; the view calls it for a file too large to read.</summary>
    public void RejectPicture(AvatarProblem problem) => PictureError = AppText.Get(problem == AvatarProblem.TooLarge
        ? "granary.profiles.editor.pictureTooLarge" : "granary.profiles.editor.pictureNotAnImage");

    /// <summary>Remove selected file: the new image goes; the uploaded one stays unless a preset replaced it.</summary>
    public void RemoveNewPicture()
    {
        NewPicture = null;
        PictureError = "";
        if (UploadedPicture is not null && SelectedPreset is null)
        {
            RemoveUploadedPicture = false;
        }
    }

    /// <summary>Delete image: the profile's uploaded picture goes with the save.</summary>
    public void DeleteUploadedPicture()
    {
        _pictureSaved = false;
        NewPicture = null;
        RemoveUploadedPicture = true;
    }

    // The update's avatar: left out while no preset was picked or put back, and while the uploaded picture stays or goes
    // through its own call, as the web's handleSubmit. A new image is left out too: it replaces the picture through its own
    // call, and one that fails leaves the old picture, not none. So is a picture already saved by a try that failed after it.
    private Change<string> AvatarChange(bool keepsUpload, bool deletesUpload) =>
        !_presetChanged || keepsUpload || deletesUpload || NewPicture is not null || _pictureSaved ? Change<string>.Keep
        : SelectedPreset is { } preset ? Change<string>.To(ProfileAvatarPresets.Reference(preset.Id))
        : Change<string>.Clear;

    private string PictureFileName => _pictureName.Length > 0 ? _pictureName : "avatar";
}
