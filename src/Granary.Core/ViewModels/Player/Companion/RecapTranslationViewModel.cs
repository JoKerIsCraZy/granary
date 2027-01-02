using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api.Companion;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Player.Companion;

/// <summary>
/// What a recap says of its translation, at the foot of its section (the web's <c>TranslationRow.tsx</c>): from which
/// language it is, with a button between the translation and the recap as written. While the translation is being written,
/// or failed, the text is the original and the line says so.
/// </summary>
public sealed partial class RecapTranslationViewModel : ObservableObject
{
    private readonly Func<Action, CompanionQuery<CompanionRead>> _readOriginal;
    private readonly Func<CompanionRead, RecapSection?> _pick;
    private readonly Action _changed;
    private CompanionQuery<CompanionRead>? _original;
    private bool _isAsked;

    internal RecapTranslationViewModel(Func<Action, CompanionQuery<CompanionRead>> readOriginal, Func<CompanionRead, RecapSection?> pick, Action changed)
    {
        _readOriginal = readOriginal;
        _pick = pick;
        _changed = changed;
    }

    /// <summary>"Translated from Spanish", or how the translation stands; empty while the original shows.</summary>
    [ObservableProperty]
    public partial string Status { get; private set; } = "";

    /// <summary>"Show original" or "Show translation"; empty without a finished translation.</summary>
    [ObservableProperty]
    public partial string ToggleLabel { get; private set; } = "";

    [ObservableProperty]
    public partial string Error { get; private set; } = "";

    /// <summary>The recap as written, once the viewer asked for it and it arrived; the translation stays until then.</summary>
    internal RecapSection? Original => _isAsked && _original?.Data is { } read ? _pick(read) : null;

    /// <summary>Follows the section as the server translates it; null shows nothing.</summary>
    internal void Update(RecapSection? translated)
    {
        string state = translated?.Translation?.State ?? "";
        bool isTranslated = state == CompanionStates.Ready && translated?.Language is { Length: > 0 };
        bool showsOriginal = Original is not null;
        Status = state switch
        {
            CompanionStates.Preparing => AppText.Get("web.player.companion.translation.translating"),
            CompanionStates.Failed => AppText.Get("web.player.companion.translation.failed"),
            _ when isTranslated && !showsOriginal =>
                AppText.Get("web.player.companion.translation.from", "language", TrackText.LanguageName(translated!.Language)),
            _ => "",
        };
        ToggleLabel = !isTranslated ? ""
            : AppText.Get(showsOriginal ? "web.player.companion.translation.showTranslation" : "web.player.companion.translation.showOriginal");
        Error = isTranslated && _isAsked && !showsOriginal && _original?.HasFailed == true
            ? AppText.Get("web.player.companion.translation.originalFailed")
            : "";
    }

    /// <summary>The section goes on with another recap, or left the screen: a translation shows again.</summary>
    internal void Reset()
    {
        _original?.Stop();
        _original = null;
        _isAsked = false;
    }

    [RelayCommand]
    private void Toggle()
    {
        _isAsked = Original is null;
        if (_isAsked)
        {
            bool isFirst = _original is null;
            _original ??= _readOriginal(_changed);
            if (isFirst || _original.HasFailed)
            {
                _ = _original.RefreshAsync();
            }
        }
        _changed();
    }
}
