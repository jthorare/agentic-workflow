using System.Buffers;
using System.Text;
using System.Text.Json;

namespace Aw.Meta.Features.ProblemSync;

/// <summary>
/// One session's problem-sync memory, kept as one key-value row: the open problems by key and the overrides already reported
/// (their ids). A row that does not parse reads as empty, so the next sync rebuilds it from the file.
/// </summary>
/// <param name="Open">The open problems by key.</param>
/// <param name="SeenOverrides">The ids of the overrides already reported, from the last file read.</param>
internal sealed record ProblemMemory(IReadOnlyDictionary<string, ProblemState> Open, IReadOnlyList<string> SeenOverrides)
{
    private const int Version = 1;

    internal static ProblemMemory Empty { get; } = new(new Dictionary<string, ProblemState>(StringComparer.Ordinal), []);

    internal bool IsEmpty => Open.Count == 0 && SeenOverrides.Count == 0;

    internal string ToJson()
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteNumber("v", Version);
            writer.WriteStartObject("open");
            foreach (var (key, state) in Open.OrderBy(static e => e.Key, StringComparer.Ordinal))
            {
                writer.WriteStartObject(key);
                writer.WriteString("kind", state.Kind);
                writer.WriteString("resource", state.Resource);
                writer.WriteString("tool", state.Tool);
                writer.WriteNumber("failures", state.Failures);
                writer.WriteNumber("denies", state.Denies);
                writer.WriteNumber("advisories", state.Advisories);
                writer.WriteEndObject();
            }

            writer.WriteEndObject();
            writer.WriteStartArray("seen");
            foreach (var id in SeenOverrides)
            {
                writer.WriteStringValue(id);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    internal static ProblemMemory Parse(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return Empty;
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("v", out var version) || !version.TryGetInt32(out var number) || number != Version)
            {
                return Empty;
            }

            return new ProblemMemory(OpenOf(root), SeenOf(root));
        }
        catch (JsonException)
        {
            return Empty;
        }
    }

    private static Dictionary<string, ProblemState> OpenOf(JsonElement root)
    {
        var open = new Dictionary<string, ProblemState>(StringComparer.Ordinal);
        if (root.TryGetProperty("open", out var entries) && entries.ValueKind == JsonValueKind.Object)
        {
            foreach (var entry in entries.EnumerateObject().Where(static e => e.Value.ValueKind == JsonValueKind.Object))
            {
                var value = entry.Value;
                open[entry.Name] = new ProblemState(Text(value, "kind"), Text(value, "resource"), Text(value, "tool"), Count(value, "failures"), Count(value, "denies"), Count(value, "advisories"));
            }
        }

        return open;
    }

    private static List<string> SeenOf(JsonElement root)
    {
        var seen = new List<string>();
        if (root.TryGetProperty("seen", out var ids) && ids.ValueKind == JsonValueKind.Array)
        {
            seen.AddRange(ids.EnumerateArray().Where(static i => i.ValueKind == JsonValueKind.String).Select(static i => i.GetString() ?? string.Empty));
        }

        return seen;
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;

    private static int Count(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) ? number : 0;
}
