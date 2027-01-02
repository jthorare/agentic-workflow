using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Aw.Hooks.Features.Install;

/// <summary>Changes one member of a JSON text and leaves every other byte, comments included, as it was.</summary>
internal static class JsonText
{
    internal static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    private static readonly JsonReaderOptions _reader = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    private static readonly JsonWriterOptions _writer = new() { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private sealed record Member(string Name, int Start, int ValueStart, int End);

    private sealed record Container(int Open, int Close, int Depth, List<Member> Members);

    /// <summary>Sets or adds a member of the root object, or of the root's <paramref name="parent"/> object, which is made when missing.</summary>
    internal static string Set(string text, string? parent, string name, JsonNode value)
    {
        var utf8 = Encoding.UTF8.GetBytes(text);
        if (Find(utf8, parent) is not { } container)
        {
            return Set(text, parent: null, parent ?? name, new JsonObject { [name] = value });
        }

        var pad = new string(' ', 2 * container.Depth);
        var json = Write(value).Replace("\n", "\n" + pad, StringComparison.Ordinal);
        if (container.Members.FindLast(m => m.Name == name) is { } member)
        {
            return Splice(utf8, member.ValueStart, member.End, json);
        }

        var added = $"\n{pad}{Write(JsonValue.Create(name))}: {json}";
        return container.Members.Count > 0
            ? Splice(utf8, container.Members[^1].End, container.Members[^1].End, "," + added)
            : Splice(utf8, container.Open + 1, container.Open + 1, added + "\n" + pad[2..]);
    }

    /// <summary>Removes a member with its comma. Text without it comes back unchanged.</summary>
    internal static string Remove(string text, string? parent, string name)
    {
        var utf8 = Encoding.UTF8.GetBytes(text);
        if (Find(utf8, parent) is not { } container || container.Members.FindIndex(m => m.Name == name) is not (>= 0 and var at))
        {
            return text;
        }

        var member = container.Members[at];
        if (Comma(utf8, member.End) is { } after)
        {
            return Splice(utf8, member.Start, SkipBlanks(utf8, after + 1), "");
        }

        var start = BlanksBefore(utf8, member.Start);
        if (at == 0)
        {
            return Splice(utf8, start, SkipBlanks(utf8, member.End) == container.Close ? container.Close : member.End, "");
        }

        var shorter = Splice(utf8, start, member.End, "");
        return Comma(utf8, container.Members[at - 1].End) is { } before && before < start
            ? Splice(Encoding.UTF8.GetBytes(shorter), before, before + 1, "") : shorter;
    }

    private static Container? Find(byte[] utf8, string? parent)
    {
        var reader = new Utf8JsonReader(utf8, _reader);
        _ = reader.Read();
        return Read(ref reader, parent, depth: 1);
    }

    // The members of the object the reader stands on, or of its member 'parent'; null when that member isn't there.
    private static Container? Read(ref Utf8JsonReader reader, string? parent, int depth)
    {
        var open = (int)reader.TokenStartIndex;
        var members = new List<Member>();
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            var start = (int)reader.TokenStartIndex;
            var name = reader.GetString() ?? "";
            _ = reader.Read();
            if (name == parent)
            {
                return Read(ref reader, parent: null, depth + 1);
            }

            var value = (int)reader.TokenStartIndex;
            reader.Skip();
            members.Add(new Member(name, start, value, (int)reader.BytesConsumed));
        }

        return parent is null ? new Container(open, (int)reader.TokenStartIndex, depth, members) : null;
    }

    private static int? Comma(byte[] utf8, int from)
    {
        for (var i = SkipBlanks(utf8, from); i < utf8.Length; i = SkipBlanks(utf8, i))
        {
            if (utf8[i] != (byte)'/')
            {
                return utf8[i] == (byte)',' ? i : null;
            }

            var block = utf8[i + 1] == (byte)'*';
            var end = utf8.AsSpan(i + 2).IndexOf(block ? "*/"u8 : "\n"u8);
            if (end < 0)
            {
                return null;
            }

            i += end + (block ? 4 : 3);
        }

        return null;
    }

    private static int SkipBlanks(byte[] utf8, int from)
    {
        while (from < utf8.Length && utf8[from] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
        {
            from++;
        }

        return from;
    }

    private static int BlanksBefore(byte[] utf8, int from)
    {
        while (utf8[from - 1] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
        {
            from--;
        }

        return from;
    }

    private static string Splice(byte[] utf8, int start, int end, string text) =>
        Encoding.UTF8.GetString(utf8, 0, start) + text + Encoding.UTF8.GetString(utf8, end, utf8.Length - end);

    private static string Write(JsonNode value)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, _writer))
        {
            value.WriteTo(writer);
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}
