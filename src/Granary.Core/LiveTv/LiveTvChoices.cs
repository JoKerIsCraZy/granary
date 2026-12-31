using System.Text.Json;
using System.Text.Json.Serialization;
using Granary.Core.Auth;
using Granary.Core.IO;
using Microsoft.Extensions.Logging;

namespace Granary.Core.LiveTv;

/// <summary>How On Now lists the channels: cards, shelves of cards by collection, or a dense list.</summary>
public enum OnNowLayout
{
    Cards,
    Shelves,
    List,
}

/// <summary>The two ways Live TV shows what is on.</summary>
public enum LiveTvView
{
    /// <summary>Every channel's schedule on a time grid.</summary>
    FullGuide,

    OnNow,
}

/// <summary>What the guide's programs are tinted by.</summary>
public enum GuideColorBy
{
    /// <summary>What a program is: sports, news, a movie.</summary>
    Type,

    /// <summary>The color its channel was given.</summary>
    Channel,
    None,
}

/// <summary>How a profile left Live TV; each part is null until the viewer chose it.</summary>
/// <param name="CollectionId">The collection the page was narrowed to. A collection and a group are one pick.</param>
/// <param name="Group">The group it was narrowed to, by its name; it goes with the favorites.</param>
/// <param name="ListsByGroup">The player's channel list was last browsed by group: it opens on the playing channel's.</param>
/// <param name="CompactRows">The guide's rows are low, with one line of text.</param>
/// <param name="HidesDetails">The details beside the guide were closed: they are open until then.</param>
/// <param name="HomePlaces">Where On Now rows with cards stood on Home the last time, held there until they are read again.</param>
public sealed record LiveTvChoice(OnNowLayout? Layout = null, string? CollectionId = null, bool FavoritesOnly = false, string? Group = null,
    bool ListsByGroup = false, LiveTvView? View = null, bool CompactRows = false, bool HidesDetails = false, GuideColorBy? ColorBy = null,
    IReadOnlyList<HomeOnNowPlace>? HomePlaces = null)
{
    public static LiveTvChoice None { get; } = new();
}

/// <summary>Where an On Now row stands on Home: right after a section, or at the top.</summary>
public sealed record HomeOnNowPlace(string Id, string? After);

/// <summary>
/// How each profile left Live TV on this PC, so the page opens that way again: <c>live-tv.json</c>, as the web keeps it in the
/// browser (<c>lib/tv/guideView.ts</c>). A file that cannot be read starts from the defaults, and one that cannot be written
/// is logged: the page works either way.
/// </summary>
public sealed class LiveTvChoices
{
    private readonly string _filePath;
    private readonly ISessionManager _session;
    private readonly ILogger<LiveTvChoices> _logger;
    // Saves one at a time, each the choices as they are when its turn comes, so the last one written is the latest.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Lock _lock = new();
    private readonly Dictionary<string, LiveTvChoice> _profiles;
    private int? _guideColumn;

    public LiveTvChoices(string filePath, ISessionManager session, ILogger<LiveTvChoices> logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        _filePath = Path.GetFullPath(filePath);
        _session = session;
        _logger = logger;
        (_profiles, _guideColumn) = Load();
    }

    public static string DefaultPath => Path.Combine(AppPaths.DataDirectory, "live-tv.json");

    /// <summary>The save in flight, for tests.</summary>
    internal Task Saving { get; private set; } = Task.CompletedTask;

    /// <summary>The acting profile's.</summary>
    public LiveTvChoice Current
    {
        get
        {
            lock (_lock)
            {
                return Key() is { } key ? _profiles.GetValueOrDefault(key) ?? LiveTvChoice.None : LiveTvChoice.None;
            }
        }
    }

    /// <summary>How wide the viewer made the guide's column of channels on this PC, whichever profile it was; null for the usual width.</summary>
    public int? GuideColumn
    {
        get
        {
            lock (_lock)
            {
                return _guideColumn;
            }
        }
        set
        {
            lock (_lock)
            {
                if (_guideColumn != value)
                {
                    _guideColumn = value;
                    Saving = SaveAsync();
                }
            }
        }
    }

    /// <summary>Keeps <paramref name="change"/> of the acting profile's choices for the next visit.</summary>
    public void Remember(Func<LiveTvChoice, LiveTvChoice> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        lock (_lock)
        {
            if (Key() is not { } key)
            {
                return;
            }
            var before = _profiles.GetValueOrDefault(key) ?? LiveTvChoice.None;
            var next = change(before);
            if (next == before)
            {
                return;
            }
            if (next == LiveTvChoice.None)
            {
                _profiles.Remove(key);
            }
            else
            {
                _profiles[key] = next;
            }
            Saving = SaveAsync();
        }
    }

    private string? Key() => _session is { ActiveServer: { } server, ProfileId: { } profile } ? $"{server.Id}/{profile}" : null;

    private (Dictionary<string, LiveTvChoice> Profiles, int? GuideColumn) Load()
    {
        try
        {
            if (File.Exists(_filePath)
                && JsonSerializer.Deserialize(File.ReadAllText(_filePath), LiveTvChoicesJsonContext.Default.LiveTvChoicesFile) is { } file)
            {
                return ((file.Profiles ?? new Dictionary<string, LiveTvChoice>()).Where(pair => pair.Value is not null)
                    .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal), file.GuideColumn);
            }
        }
        catch (Exception ex)
        {
            // Whatever the file or the disk does, the app starts: the page opens as it comes.
            _logger.LogWarning(ex, "How Live TV was left could not be read; it opens as it comes");
        }
        return (new Dictionary<string, LiveTvChoice>(StringComparer.Ordinal), null);
    }

    private async Task SaveAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            LiveTvChoicesFile file;
            lock (_lock)
            {
                file = new LiveTvChoicesFile(new Dictionary<string, LiveTvChoice>(_profiles, StringComparer.Ordinal), _guideColumn);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(_filePath)!);
            byte[] json = JsonSerializer.SerializeToUtf8Bytes(file, LiveTvChoicesJsonContext.Default.LiveTvChoicesFile);
            await Task.Run(() => SafeFile.WriteWhole(_filePath, temp => File.WriteAllBytes(temp, json))).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // Never the click's to fail: the page keeps the choice for this run.
            _logger.LogWarning(ex, "How Live TV was left could not be saved");
        }
        finally
        {
            _gate.Release();
        }
    }
}

/// <summary><c>live-tv.json</c>: each profile's choices, by "server id/profile id", and this PC's own.</summary>
internal sealed record LiveTvChoicesFile(IReadOnlyDictionary<string, LiveTvChoice>? Profiles, int? GuideColumn = null);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, WriteIndented = true, UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault)]
[JsonSerializable(typeof(LiveTvChoicesFile))]
internal sealed partial class LiveTvChoicesJsonContext : JsonSerializerContext;
