using System.Text.Json;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api.Ebooks;
using Granary.Core.Reader;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Reader;

public sealed partial class ReaderViewModel
{
    private readonly Dictionary<string, AddEbookNote> _pendingNotes = new(StringComparer.Ordinal);

    [ObservableProperty]
    public partial IReadOnlyList<EbookNote> Notes { get; private set; } = [];

    [ObservableProperty]
    public partial bool CanAnnotate { get; private set; }

    [ObservableProperty]
    public partial bool SavingNote { get; private set; }

    private async Task LoadNotesAsync(EbookViewer v, EbookCapability capability, CancellationToken ct)
    {
        if (!capability.GuardedAnnotations)
        {
            return;
        }
        try
        {
            var notes = await api.NotesAsync(v, ct);
            if (Live(ct))
            {
                Notes = notes;
                CanAnnotate = true;
            }
        }
        catch (Exception ex) when (Expected(ex) && !Denied(ex))
        {
            if (Live(ct))
            {
                Warning = AppText.Get("web.reader.sync.annotationsFailed");
            }
        }
    }

    public Task<bool> BookmarkAsync(double? fraction = null) => AddAsync("bookmark", "Bookmark", null, null, fraction);
    public Task<bool> AddNoteAsync(string note) => string.IsNullOrWhiteSpace(note) ? Task.FromResult(false) : AddAsync("note", note.Trim(), null, null);
    public Task<bool> HighlightAsync(string text, int chapter, int start) =>
        string.IsNullOrWhiteSpace(text) || Book is null || chapter < 0 || chapter >= Book.Chapters.Count || start < 0 ||
        start > Book.Chapters[chapter].Text.Length || !Book.Chapters[chapter].Text.AsSpan(start).StartsWith(text, StringComparison.Ordinal)
            ? Task.FromResult(false) : AddAsync("highlight", null, text, (chapter, start));

    private Task<bool> AddAsync(string kind, string? note, string? selectedText, (int Chapter, int Start)? selection, double? fraction = null)
    {
        if (File is not { } file || !Ready || note?.Length > 8192 || selectedText?.Length > 8192)
        {
            return Task.FromResult(false);
        }
        string location = ReadingPlace.Location(fraction ?? Progress);
        var metadata = new JsonObject { ["format"] = file.Format, ["file_id"] = file.Id };
        if (selection is { } selected)
        {
            metadata["chapter"] = selected.Chapter;
            metadata["offset"] = selected.Start;
            location = ReadingPlace.Location(Book!.Fraction(selected.Chapter, (double)selected.Start / Math.Max(1, Book.Chapters[selected.Chapter].Text.Length)));
        }

        // A POST that lost its reply may have succeeded. Retrying the same intent must reuse its id.
        var change = _pendingNotes.Values.FirstOrDefault(p => p.Kind == kind && p.Location == location && p.Note == note &&
            p.SelectedText == selectedText && JsonNode.DeepEquals(metadata, p.Metadata)) ??
            new AddEbookNote(Guid.NewGuid().ToString("D"), kind, location, note, selectedText, selection is null ? null : "highlight",
                selection is null ? null : "#facc15", metadata);
        return WriteNoteAsync(null, change, null);
    }

    public Task<bool> EditAsync(EbookNote note, string text) => text.Length <= 8192 ? WriteNoteAsync(note, null, text) : Task.FromResult(false);
    public Task<bool> DeleteAsync(EbookNote note) => WriteNoteAsync(note, null, null);

    private async Task<bool> WriteNoteAsync(EbookNote? old, AddEbookNote? change, string? text)
    {
        if (!CanAnnotate || !Ready || SavingNote || _viewer is not { } v || _visit is null || !Live(_visit.Token) ||
            (old is not null && (!old.CanEdit || !Notes.Any(n => ReferenceEquals(n, old)))))
        {
            return false;
        }
        var ct = _visit.Token;
        SavingNote = true;
        try
        {
            EbookNote? saved = null;
            if (change is not null)
            {
                _pendingNotes[change.Id] = change;
                saved = await api.AddAsync(v, change, ct);
            }
            else if (text is not null)
            {
                saved = await api.EditAsync(v, old!, text, ct);
            }
            else
            {
                await api.DeleteAsync(v, old!, ct);
            }
            if (!Live(ct))
            {
                return false;
            }
            if (saved is not null && (saved.ContentId != v.ContentId || saved.Id != (change?.Id ?? old!.Id)))
            {
                throw new JsonException();
            }

            string id = saved?.Id ?? old!.Id;
            var others = Notes.Where(n => n.Id != id);
            Notes = saved is null ? [.. others] : [saved, .. others];
            if (change is not null)
            {
                _pendingNotes.Remove(change.Id);
            }
            return true;
        }
        catch (Exception ex) when (Expected(ex))
        {
            if (Denied(ex))
            {
                Fail(ex, ct);
            }
            else if (Live(ct))
            {
                Warning = AppText.Get("web.reader.sync.annotationsFailed");
            }
            return false;
        }
        finally
        {
            if (Live(ct))
            {
                SavingNote = false;
            }
        }
    }
}
