using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api;
using Granary.Core.LiveTv;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>A zone to pick: "Zurich · Central European Time".</summary>
public sealed record LiveTvZoneChoice(string Id, string Label);

/// <summary>
/// The choice of the zone Live TV shows its times in: this PC's, or one the profile names, which goes with it to its other
/// devices (the web's <c>TimeZoneDialog.tsx</c>).
/// </summary>
public sealed partial class LiveTvTimeZoneViewModel : ObservableObject
{
    private readonly LiveTvTimeZone _timeZone;
    private readonly DateTimeOffset _now;
    private readonly ILogger _logger;
    private List<LiveTvZoneChoice>? _choices;

    internal LiveTvTimeZoneViewModel(LiveTvTimeZone timeZone, DateTimeOffset now, ILogger logger)
    {
        _timeZone = timeZone;
        _now = now;
        _logger = logger;
        FollowsDevice = timeZone.Chosen is null;
        ZoneId = timeZone.Zone.Id;
        Matches = [];
    }

    public string Description => AppText.Get("web.tv.timeZone.description", ("label", AppText.Get("web.tv.title")));

    /// <summary>This PC's zone, under "Use this device’s time zone".</summary>
    public string DeviceName => TvZone.OfDevice().Name(_now);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NamesZone))]
    public partial bool FollowsDevice { get; set; }

    public bool NamesZone
    {
        get => !FollowsDevice;
        set => FollowsDevice = !value;
    }

    /// <summary>The zone in the box; it counts once the profile names one.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZoneLabel))]
    public partial string ZoneId { get; private set; }

    public string ZoneLabel => Label(ZoneId);

    /// <summary>The zones with every word typed in their name or id.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<LiveTvZoneChoice> Matches { get; private set; }

    [ObservableProperty]
    public partial bool IsSaving { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string Error { get; private set; } = "";

    public bool HasError => Error.Length > 0;

    /// <summary>Lists the zones for what is typed; every one for nothing, by city.</summary>
    public void Find(string typed)
    {
        // Naming several hundred zones takes a moment, so only once they are asked for.
        _choices ??= [.. TvZone.Choices().Select(id => new LiveTvZoneChoice(id, Label(id))).OrderBy(choice => choice.Label, StringComparer.CurrentCultureIgnoreCase)];
        Matches = TvGroups.Matching(_choices, typed, choice => $"{choice.Label} {choice.Id} {choice.Id.Replace('_', ' ')}");
    }

    public void Choose(LiveTvZoneChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);
        ZoneId = choice.Id;
        FollowsDevice = false;
    }

    /// <summary>Saves the choice; true once it stands, false with <see cref="Error"/> set.</summary>
    public async Task<bool> SaveAsync()
    {
        string? chosen = FollowsDevice ? null : ZoneId;
        if (IsSaving)
        {
            return false;
        }
        if (chosen == _timeZone.Chosen)
        {
            return true;
        }
        IsSaving = true;
        Error = "";
        try
        {
            await _timeZone.ChooseAsync(chosen);
            return true;
        }
        catch (Exception ex) when (LibraryErrors.IsExpected(ex) || ex is ProfileChangedException or InvalidOperationException)
        {
            _logger.LogWarning(ex, "Could not save the time zone of Live TV");
            // The server keeps its own list of zones and refuses a name it does not have.
            Error = ex is SiloApiException { Status: 400 or 422 } && chosen is not null
                ? AppText.Get("web.tv.timeZone.refused", ("zone", ZoneLabel), ("current", _timeZone.Zone.Name(_now)))
                : BrowseFailureText.Describe(ex, AppText.Get("web.tv.timeZone.saveFailed"));
            return false;
        }
        finally
        {
            IsSaving = false;
        }
    }

    private string Label(string id) => TvZone.Find(id)?.ChoiceLabel(_now) ?? id;
}
