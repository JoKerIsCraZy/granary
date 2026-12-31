using System.Text;
using System.Text.Json;

namespace Granary.Core.Overlays;

/// <summary>
/// The members of a stored badge document that Granary keeps as they came: a JSON object as text, null for none. A save
/// replaces the whole document, so what another client wrote goes back with it.
/// </summary>
internal static class KeptMembers
{
    /// <summary>The members of <paramref name="value"/> other than <paramref name="read"/>.</summary>
    public static string? Of(JsonElement value, IReadOnlyCollection<string> read)
    {
        var others = value.EnumerateObject().Where(member => !read.Contains(member.Name)).ToList();
        return others.Count == 0 ? null : Text(writer =>
        {
            foreach (var member in others)
            {
                member.WriteTo(writer);
            }
        });
    }

    /// <summary>Writes the kept members into the object being written.</summary>
    public static void Write(Utf8JsonWriter writer, string? kept)
    {
        if (kept is null)
        {
            return;
        }
        using var document = JsonDocument.Parse(kept);
        foreach (var member in document.RootElement.EnumerateObject())
        {
            member.WriteTo(writer);
        }
    }

    /// <summary>
    /// The kept members with <paramref name="name"/> as <paramref name="write"/> writes it, or without it for a null
    /// <paramref name="write"/>; null when none is left.
    /// </summary>
    public static string? With(string? kept, string name, Action<Utf8JsonWriter>? write)
    {
        using var document = kept is null ? null : JsonDocument.Parse(kept);
        var members = document?.RootElement.EnumerateObject().ToList() ?? [];
        var others = members.Where(member => member.Name != name).ToList();
        if (write is null && others.Count == 0)
        {
            return null;
        }
        return Text(writer =>
        {
            foreach (var member in others)
            {
                member.WriteTo(writer);
            }
            if (write is not null)
            {
                writer.WritePropertyName(name);
                write(writer);
            }
        });
    }

    /// <summary>As the other, with <paramref name="name"/> as an object, given as text.</summary>
    public static string? WithObject(string? kept, string name, string? members) =>
        With(kept, name, members is null ? null : writer => writer.WriteRawValue(members));

    /// <summary>Whether anything is stored under <paramref name="name"/>, also what Granary does not draw.</summary>
    public static bool Has(string? kept, string name)
    {
        if (kept is null)
        {
            return false;
        }
        using var document = JsonDocument.Parse(kept);
        return document.RootElement.TryGetProperty(name, out _);
    }

    /// <summary>The object stored under <paramref name="name"/>, as text; null when there is none.</summary>
    public static string? ObjectOf(string? kept, string name)
    {
        if (kept is null)
        {
            return null;
        }
        using var document = JsonDocument.Parse(kept);
        return document.RootElement.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object ? value.GetRawText() : null;
    }

    private static string Text(Action<Utf8JsonWriter> write)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            write(writer);
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
