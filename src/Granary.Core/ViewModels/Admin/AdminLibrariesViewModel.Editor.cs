using System.Text.Json;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using static Granary.Core.Api.Admin.AdminLibrariesApi;

namespace Granary.Core.ViewModels.Admin;

public sealed partial class AdminLibrariesViewModel
{
    private readonly HashSet<string> _folderCursors = new(StringComparer.Ordinal);
    private string _folderPath = "";
    private string _folderPrefix = "";
    private string? _nextFolder;
    private string? _translationLibrary;

    public FolderPage? Directory { get; private set; }
    public bool MoreFolders => _nextFolder is not null;
    public bool TranslationsEnabled { get; private set; }
    public string? TextProvider { get; private set; }
    public string? TextProviderName { get; private set; }
    public IReadOnlyList<LibraryTranslation> Translations { get; private set; } = [];
    public bool ChainLoaded { get; private set; }
    public ManagedLibrary? Saved { get; private set; }
    public const int MaxPosterBytes = 10 * 1024 * 1024;

    private void ClearEditor()
    {
        Directory = null;
        _folderCursors.Clear();
        _nextFolder = null;
        _folderPath = _folderPrefix = "";
        _translationLibrary = null;
        Translations = [];
        Saved = null;
        ChainLoaded = false;
        TextProvider = TextProviderName = null;
        TranslationsEnabled = false;
    }

    public Task BrowseAsync(string path, string prefix = "") => ExecuteAsync(async (actor, token) =>
    {
        _folderCursors.Clear();
        _folderPath = path;
        _folderPrefix = prefix;
        _nextFolder = null;
        Directory = null;
        await FoldersAsync(actor, token);
    });

    public Task MoreFoldersAsync() => MoreFolders ? ExecuteAsync(FoldersAsync) : Task.CompletedTask;

    private async Task FoldersAsync(AdminActor actor, CancellationToken token)
    {
        var page = await api.BrowseAsync(actor, _folderPath, _folderPrefix, _nextFolder, token);
        if (!Live(token))
        {
            return;
        }
        if (page.Items is null || page.Items.Any(item => item is null || !Valid(item.Path)) ||
            (Directory is not null && Directory.Path != page.Path))
        {
            throw new JsonException();
        }
        _nextFolder = Cursor(page.Page, _folderCursors);
        Directory = page with { Items = (Directory?.Items ?? []).Concat(page.Items).DistinctBy(f => f.Path).ToArray() };
    }

    public Task EditorAsync(ManagedLibrary? library, LibraryDraft draft) =>
        library is not null && !Listed(library) ? Task.CompletedTask : ExecuteAsync(async (actor, token) =>
        {
            ClearEditor();
            var ai = OptionalAsync(api.CapabilityAsync(actor, companion: false, token), token);
            var companion = OptionalAsync(api.CapabilityAsync(actor, companion: true, token), token);
            await Task.WhenAll(ai, companion);
            if (!Live(token))
            {
                return;
            }
            TranslationsEnabled = (await ai) is { Allowed: true, State: "available" };
            if (await companion is { State: "available" } status)
            {
                TextProvider = status.TextProvider ?? "unknown";
                if (TextProvider != "none")
                {
                    var services = await OptionalAsync(api.AiProvidersAsync(actor, token), token);
                    if (!Live(token))
                    {
                        return;
                    }
                    TextProviderName = services?.Providers?.FirstOrDefault(p => p?.UsedBy?.Contains("text") == true)?.Name;
                }
            }
            if (library is not null && TranslationsEnabled)
            {
                _translationLibrary = library.Id;
                await ReadTranslationsAsync(actor, token);
            }
            if (Live(token))
            {
                await ProvidersAsync(actor, library, draft, token);
            }
        });

    public Task ChangeTypeAsync(ManagedLibrary? library, LibraryDraft draft) => library is not null && !Listed(library)
        ? Task.CompletedTask : ExecuteAsync((actor, token) => ProvidersAsync(actor, library, draft, token));

    private async Task ProvidersAsync(AdminActor actor, ManagedLibrary? library, LibraryDraft draft, CancellationToken token)
    {
        ChainLoaded = false;
        draft.ClearProviders();
        var defaults = await OptionalAsync(api.ProvidersAsync(actor, null, draft.Type, token), token);
        if (!Live(token) || defaults is null)
        {
            return;
        }
        var current = library is null ? null : await OptionalAsync(api.ProvidersAsync(actor, library.Id, draft.Type, token), token);
        if (!Live(token) || (library is not null && current is null))
        {
            return;
        }
        if (!Complete(defaults) || current is not null && !Complete(current))
        {
            throw new JsonException();
        }
        draft.ResolveProviders(defaults, current);
        ChainLoaded = true;

        static bool Complete(LibraryProviders set) => set.Levels is not null &&
            set.Levels.All(level => level is not null && Valid(level.ContentLevel) && level.Entries is not null &&
                level.Entries.All(entry => entry is not null && Valid(entry.CapabilityId) && Valid(entry.PluginInstallationId))) &&
            set.Levels.DistinctBy(l => l.ContentLevel).Count() == set.Levels.Length;
    }

    public Task SaveAsync(ManagedLibrary? library, LibraryDraft draft)
    {
        if (!Ready || (library is not null && !Listed(library)))
        {
            return Task.CompletedTask;
        }
        if (draft.ValidationError is { } error)
        {
            Notify(error, error: true);
            return Task.CompletedTask;
        }
        var body = draft.Body(library);
        var providers = draft.ProviderBody;
        return ExecuteAsync(async (actor, token) =>
        {
            Saved = null;
            var saved = await api.SaveAsync(actor, library?.Id, body, token);
            if (!Live(token))
            {
                return;
            }
            Validate(saved);
            if (library is not null && saved.Id != library.Id)
            {
                throw new JsonException();
            }
            Saved = saved;
            Replace(saved);
            if (providers is not null && library is not null)
            {
                try
                {
                    await api.SaveProvidersAsync(actor, saved.Id, providers, token);
                }
                catch (Exception ex) when (Expected(ex) && Live(token))
                {
                    // The PATCH succeeded. Keep that response and report only the second, independent failure.
                    Notify(Text("libraryUpdated") + " " + Text("providerChainFailed"), true);
                    return;
                }
            }
            if (Live(token))
            {
                Notify(Text(library is null ? "libraryCreated" : "libraryUpdated"));
            }
        }, Text("saveFailed"));
    }

    private void Replace(ManagedLibrary saved)
    {
        int index = Libraries.ToList().FindIndex(l => l.Id == saved.Id);
        Libraries = index < 0 ? [.. Libraries, saved] : Libraries.Select(l => l.Id == saved.Id ? saved : l).ToArray();
    }

    public Task SavePosterAsync(ManagedLibrary row, byte[]? bytes, string? mediaType = null)
    {
        if (!Listed(row))
        {
            return Task.CompletedTask;
        }
        if (bytes is not null && (bytes.Length is 0 or > MaxPosterBytes || mediaType is not ("image/jpeg" or "image/png" or "image/webp")))
        {
            Notify(Text("posterUploadFailed"), true);
            return Task.CompletedTask;
        }
        return ExecuteAsync(async (actor, token) =>
        {
            if (bytes is null)
            {
                await api.RemovePosterAsync(actor, row.Id, token);
                if (!Live(token))
                {
                    return;
                }
                Replace(row with { PosterUrl = null });
            }
            else
            {
                var updated = await api.PosterAsync(actor, row.Id, bytes, mediaType!, token);
                if (!Live(token))
                {
                    return;
                }
                Validate(updated);
                if (updated.Id != row.Id)
                {
                    throw new JsonException();
                }
                Replace(updated);
            }
            Notify(Text(bytes is null ? "posterRemoved" : "posterUpdated"));
        }, Text(bytes is null ? "posterRemoveFailed" : "posterUploadFailed"));
    }

    private async Task ReadTranslationsAsync(AdminActor actor, CancellationToken token)
    {
        if (_translationLibrary is null)
        {
            return;
        }
        var jobs = await OptionalAsync(api.TranslationsAsync(actor, _translationLibrary, token), token);
        if (!Live(token) || jobs?.Jobs is null)
        {
            return;
        }
        Translations = jobs.Jobs.Where(job => job is not null && Valid(job.Id) && job.Status is "pending" or "running").ToArray();
    }

    public Task PollTranslationsAsync() => _translationLibrary is not null && Translations.Count > 0
        ? ExecuteAsync(ReadTranslationsAsync) : Task.CompletedTask;

    public Task TranslateAsync(ManagedLibrary row, string language)
    {
        if (!Listed(row) || row.Id != _translationLibrary || !TranslationsEnabled || Translations.Count > 0 ||
            string.IsNullOrWhiteSpace(language))
        {
            return Task.CompletedTask;
        }
        return ExecuteAsync(async (actor, token) =>
        {
            var job = await api.TranslateAsync(actor, row.Id, language, token);
            if (!Live(token))
            {
                return;
            }
            if (!Valid(job.Id))
            {
                throw new JsonException();
            }
            Translations = [job];
            Notify(AppText.Get("web.admin.common.libraryEditor.translate.queued"));
        }, AppText.Get("web.admin.common.libraryEditor.translate.failed"));
    }

    public Task StopTranslationAsync(ManagedLibrary row, LibraryTranslation job)
    {
        if (!Listed(row) || row.Id != _translationLibrary || !Current(Translations, job))
        {
            return Task.CompletedTask;
        }
        return ExecuteAsync(async (actor, token) =>
        {
            await api.CancelTranslationAsync(actor, row.Id, job.Id, token);
            if (Live(token))
            {
                await ReadTranslationsAsync(actor, token);
            }
        });
    }
}
