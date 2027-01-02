using System.Text.Json;
using Aw.Sindri.Core.Text;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>Reads what a proof command printed about a failed proof. A line that can't be read is passed over: the exit code alone says that the proof failed.</summary>
internal static class ProofFailureLines
{
    internal const string Marker = "SINDRI_PROOF_FAILURE_JSON:";

    private const int MaxLines = 16;

    private const int MaxField = 256;

    private const int MaxText = 1024;

    /// <summary>The failures as one line of text.</summary>
    /// <param name="stdout">The end of what the command printed.</param>
    /// <returns>The text; empty when it printed none.</returns>
    internal static string Read(ReadOnlySpan<char> stdout)
    {
        var said = new List<string>();
        foreach (var line in stdout.EnumerateLines())
        {
            var text = line.Trim();
            if (said.Count < MaxLines && text.StartsWith(Marker, StringComparison.Ordinal) && One(text[Marker.Length..].ToString()) is { } failure)
            {
                said.Add(failure);
            }
        }

        return said.Count == 0 ? string.Empty : SafeText.Line(string.Join("; ", said), MaxText);
    }

    private static string? One(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = ProofOutcomeJson.Depth });
            return document.RootElement is { ValueKind: JsonValueKind.Object } root && Text(root, "summary") is { } summary
                ? (Text(root, "metric") is { } metric ? metric + ": " : string.Empty) + summary + Values(Text(root, "expected"), Text(root, "actual"))
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string Values(string? expected, string? actual) => (expected, actual) switch
    {
        (null, null) => string.Empty,
        (null, _) => $" (got {actual})",
        (_, null) => $" (expected {expected})",
        _ => $" (expected {expected}, got {actual})",
    };

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? SafeText.Line(SafeText.Escape(value.GetString() ?? string.Empty), MaxField)
            : null;
}
