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
    /// The kept members with <paramref name="name"/> as <paramref name="write"/> writes it, from the value stored until now, or
    /// without it for a null <paramref name="write"/>.
    /// </summary>
    public static string? With(string? kept, string name, Action<Utf8JsonWriter, JsonElement?>? write)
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
                write(writer, members.Where(member => member.Name == name).Select(member => (JsonElement?)member.Value).LastOrDefault());
            }
        });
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
