using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Ebooks;
using Granary.Core.Auth;
using Granary.Core.Playback;
using Granary.Core.Reader;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Reader;

/// <summary>One reader visit. File changes keep the profile, while a change of profile clears the entire private document.</summary>
public sealed partial class ReaderViewModel(ISessionManager session, IUiDispatcher ui, CatalogApi catalog, EbookApi api, TimeProvider clock,
    ViewerStateChanges? changes = null)
    : ObservableObject
{
    private CancellationTokenSource? _visit;
    private EbookViewer? _viewer;
    private EbookCapability? _capability;
    private EbookProgress? _saved;
    private bool _canSaveProgress;
    // The server took a position the viewer moved to on this visit.
    private bool _readOn;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Ready))]
    public partial bool Busy { get; private set; }

    [ObservableProperty]
    public partial string Error { get; private set; } = "";

    [ObservableProperty]
    public partial string Warning { get; private set; } = "";

    [ObservableProperty]
    public partial string Title { get; private set; } = "";

    [ObservableProperty]
    public partial IReadOnlyList<ReaderFile> Files { get; private set; } = [];

    [ObservableProperty]
    public partial ReaderFile? File { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Ready), nameof(TurnsRightToLeft))]
    public partial ReaderBook? Book { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TurnsRightToLeft))]
    public partial ReaderSettings Settings { get; private set; } = new();

    [ObservableProperty]
    public partial double Progress { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<MangaChapter> Series { get; private set; } = [];

    public string Location { get; private set; } = "";
    public string? ContentId => _viewer?.ContentId;
    public bool Ready => !Busy && Book is not null && File is not null && _visit is not null;

    // Match the arrow keys and swipes inside Reader/Surface.js. Image pages have no writing mode.
    public bool TurnsRightToLeft => Settings.Rtl || (Book is { IsText: true } && Settings.WritingMode == "vertical-rl");

    public MangaChapter? NextChapter => Series.SkipWhile(c => c.ContentId != ContentId).Skip(1).FirstOrDefault();

    private EbookViewer? Actor(string id) => session is { State: SessionState.Ready, ActiveServer: { } server,
        Account.Id: { Length: > 0 } account, ProfileId: { Length: > 0 } profile } ? new(server.BaseUri, account, profile, id) : null;

    private bool Live(CancellationToken token) => !token.IsCancellationRequested && _visit is { } visit && visit.Token == token &&
        _viewer is { } v && v == Actor(v.ContentId);

    private static bool Denied(Exception ex) => ex is SiloApiException { Status: 401 or 403 } or ProfileChangedException;
    private static bool Expected(Exception ex) => LibraryErrors.IsExpected(ex) || ex is ProfileChangedException or IOException or InvalidDataException;
    private static bool Valid(string? value) => !string.IsNullOrWhiteSpace(value) && value is not ("." or "..");

    public async Task OpenAsync(string id, string? fileId = null)
    {
        await CloseAsync();
        if (!Valid(id) || Actor(id) is not { } v)
        {
            Error = LibraryErrors.Denied;
            return;
        }

        Busy = true;
        Error = "";
        _visit = new CancellationTokenSource();
        var ct = _visit.Token;
        _viewer = v;
        session.Changed += OnSessionChanged;
        try
        {
            var capability = await api.CapabilityAsync(v, ct);
            if (!Live(ct))
            {
                return;
            }
            if (!capability.Allowed || capability.State != "available" || !capability.ReaderFiles)
            {
                Error = LibraryErrors.Denied;
                return;
            }
            _capability = capability;
            var item = await ItemAsync(v, ct);
            if (!Live(ct))
            {
                return;
            }

            if (item.Type == CatalogItemTypes.Manga && item.Manga?.Chapters is { Count: > 0 })
            {
                Series = Chapters(item);
                if ((Series.FirstOrDefault(c => !c.Read) ?? Series.FirstOrDefault()) is { } next)
                {
                    v = v with { ContentId = next.ContentId };
                    _viewer = v;
                    item = await ItemAsync(v, ct);
                }
            }
            else if (item.Type == CatalogItemTypes.Ebook && item.SeriesId is { } series && Valid(series) && series != id)
            {
                try
                {
                    var group = await ItemAsync(v with { ContentId = series }, ct);
                    if (Live(ct))
                    {
                        Series = Chapters(group);
                    }
                }
                catch (Exception ex) when (Expected(ex) && ex is not ProfileChangedException && ex is not SiloApiException { Status: 401 })
                {
                    // An inaccessible parent must not prevent reading an individually shared chapter.
                }
            }

            if (!Live(ct))
            {
                return;
            }
            if (item.Type is not (CatalogItemTypes.Ebook or CatalogItemTypes.Manga))
            {
                Error = AppText.Get("web.reader.page.notFound");
                return;
            }
            Title = item.Title;
            Files = ReaderFile.Files(item.Versions).Where(f => !f.NeedsConversion || capability.KindleConversion).ToArray();
            if (Files.Count == 0)
            {
                Error = item.Versions.Count == 0 ? AppText.Get("web.reader.page.noFiles") : AppText.Get("web.reader.page.unsupportedFormat");
                return;
            }

            await Task.WhenAll(LoadPositionAsync(v, capability, ct), LoadConfigAsync(v, capability, ct), LoadNotesAsync(v, capability, ct));
            if (Live(ct) && ReaderFile.Choose(Files, fileId, _saved?.FileId) is { } file)
            {
                await LoadFileAsync(v, capability, file, ct);
            }
        }
        catch (Exception ex) when (Expected(ex))
        {
            Fail(ex, ct);
        }
        finally
        {
            if (Live(ct))
            {
                Busy = false;
            }
        }
    }

    private async Task<CatalogItemDetail> ItemAsync(EbookViewer viewer, CancellationToken ct)
    {
        var item = await catalog.GetItemAsAccountProfileAsync(viewer.Server, viewer.AccountId, viewer.ProfileId, viewer.ContentId, ct);
        // ItemDetailViewModel also falls back to the requested id when the server leaves it out.
        if (string.IsNullOrWhiteSpace(item.ContentId))
        {
            return item with { ContentId = viewer.ContentId };
        }
        return item.ContentId == viewer.ContentId ? item : throw new JsonException();
    }

    private static MangaChapter[] Chapters(CatalogItemDetail group) =>
        [.. (group.Manga?.Chapters ?? []).Where(c => c is not null && Valid(c.ContentId)).DistinctBy(c => c.ContentId)];

    private async Task LoadFileAsync(EbookViewer viewer, EbookCapability capability, ReaderFile file, CancellationToken ct)
    {
        var loaded = await api.OpenAsync(viewer, capability, file, ct);
        if (!Live(ct))
        {
            loaded.Dispose();
            return;
        }
        var saved = _saved?.FileId == file.Id ? _saved : null;
        Location = saved?.Location ?? "";
        Progress = loaded.IsText ? ReadingPlace.Reflow(Location, saved?.Progress ?? 0, loaded) :
            ReadingPlace.Clamp(saved?.Progress ?? 0);
        File = file;
        Book = loaded;
    }

    public async Task SwitchFileAsync(string id)
    {
        if (Busy || _visit is null || _viewer is not { } v || _capability is not { } capability ||
            (File?.Id == id && Ready) || Files.FirstOrDefault(f => f.Id == id) is not { } next)
        {
            return;
        }
        Busy = true;
        var ct = _visit.Token;
        try
        {
            await FlushAsync();
            if (Live(ct))
            {
                Error = "";
                DropBook();
                await LoadFileAsync(v, capability, next, ct);
            }
        }
        catch (Exception ex) when (Expected(ex))
        {
            Fail(ex, ct);
        }
        finally
        {
            if (Live(ct))
            {
                Busy = false;
            }
        }
    }

    private void Fail(Exception ex, CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
        {
            return;
        }
        if (Denied(ex) || !Live(ct))
        {
            Clear();
            Error = LibraryErrors.Denied;
            return;
        }

        Error = ex switch
        {
            ReaderFileException { TooLarge: true } => AppText.Get("granary.reader.tooLarge"),
            ReaderFileException => AppText.Get("web.reader.error.fileEmpty"),
            InvalidDataException => AppText.Get("web.reader.error.unsupportedOrCorrupted"),
            _ => LibraryErrors.Describe(ex),
        };
    }

    private void OnSessionChanged(object? sender, EventArgs args)
    {
        var active = _visit;
        if (ui.HasThreadAccess)
        {
            Check();
        }
        else
        {
            ui.Post(Check);
        }
        void Check()
        {
            if (ReferenceEquals(active, _visit) && _viewer is { } v && v != Actor(v.ContentId))
            {
                Clear();
                Error = LibraryErrors.Denied;
            }
        }
    }

    private void DropBook()
    {
        var previous = Book;
        Book = null;
        previous?.Dispose();
        File = null;
        Progress = 0;
        Location = "";
    }

    public async Task CloseAsync()
    {
        var visit = _visit;
        if (visit is null)
        {
            return;
        }
        if (Live(visit.Token) && Book is not null)
        {
            Busy = true;
            await FlushAsync();
        }
        if (ReferenceEquals(visit, _visit))
        {
            Clear();
        }
    }

    private void Clear()
    {
        session.Changed -= OnSessionChanged;
        var visit = _visit;
        _visit = null;
        _viewer = null;
        _capability = null;
        visit?.Cancel();
        visit?.Dispose();
        bool readOn = _readOn;
        ResetSync();
        DropBook();
        Series = [];
        Files = [];
        Settings = new();
        Title = "";
        Busy = false;
        Warning = "";
        if (readOn)
        {
            // Continue Reading and the progress on the cards. Once for the visit, however it ended, not with every save.
            changes?.Report();
        }
    }
}
