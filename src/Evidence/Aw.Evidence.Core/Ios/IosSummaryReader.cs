using System.Text.Json;
using Aw.Kernel;

namespace Aw.Evidence.Core.Ios;

/// <summary>Reads the summary.json of an ios-run.</summary>
public static class IosSummaryReader
{
    /// <summary>Reads a summary.json when it is an ios-run's.</summary>
    /// <param name="utf8Json">The file's bytes.</param>
    /// <param name="options">The package's AwJson options.</param>
    /// <returns>The summary, null when the file is another kind of run's, or AW-EVIDENCE-001.</returns>
    public static Result<IosSummary?> Read(ReadOnlySpan<byte> utf8Json, JsonSerializerOptions options) =>
        SchemaOf(utf8Json) != IosSummary.SchemaName
            ? Results.Success<IosSummary?>(value: null)
            : JsonInput.Read<IosSummary>(utf8Json, options, EvidenceErrors.Invalid).Map(static s => (IosSummary?)s);

    // Malformed JSON has no schema here; the reader of the run's own kind then says what is wrong with it.
    private static string? SchemaOf(ReadOnlySpan<byte> utf8Json)
    {
        try
        {
            var reader = new Utf8JsonReader(utf8Json);
            using var document = JsonDocument.ParseValue(ref reader);
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object && root.TryGetProperty("schema", out var schema) && schema.ValueKind == JsonValueKind.String
                ? schema.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
