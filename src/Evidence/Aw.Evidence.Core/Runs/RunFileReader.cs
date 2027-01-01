using System.Text.Json;
using Aw.Evidence.Core.Ios;
using Aw.Kernel;

namespace Aw.Evidence.Core.Runs;

/// <summary>Reads run files written by this build; another schema is refused.</summary>
public static class RunFileReader
{
    /// <summary>Reads summary.json.</summary>
    /// <param name="utf8Json">The file's bytes.</param>
    /// <param name="options">The package's AwJson options.</param>
    /// <returns>The summary, or AW-EVIDENCE-001.</returns>
    public static Result<RunSummary> Summary(ReadOnlySpan<byte> utf8Json, JsonSerializerOptions options) =>
        JsonInput.Read<RunSummary>(utf8Json, options, EvidenceErrors.Invalid)
            .Bind(static s => s.Schema == RunSummary.SchemaName ? Results.Success(s) : WrongSchema<RunSummary>(s.Schema, RunSummary.SchemaName));

    /// <summary>Reads parity.json.</summary>
    /// <param name="utf8Json">The file's bytes.</param>
    /// <param name="options">The package's AwJson options.</param>
    /// <returns>The summary, or AW-EVIDENCE-001.</returns>
    public static Result<ParitySummary> Parity(ReadOnlySpan<byte> utf8Json, JsonSerializerOptions options) =>
        JsonInput.Read<ParitySummary>(utf8Json, options, EvidenceErrors.Invalid)
            .Bind(static s => s.Schema == ParitySummary.SchemaName ? Results.Success(s) : WrongSchema<ParitySummary>(s.Schema, ParitySummary.SchemaName));

    /// <summary>Reads the summary.json of an ios-run.</summary>
    /// <param name="utf8Json">The file's bytes.</param>
    /// <param name="options">The package's AwJson options.</param>
    /// <returns>The summary, null when the file is another kind of run's, or AW-EVIDENCE-001.</returns>
    public static Result<IosSummary?> Ios(ReadOnlySpan<byte> utf8Json, JsonSerializerOptions options) =>
        SchemaOf(utf8Json) != IosSummary.SchemaName ? Results.Success<IosSummary?>(value: null) : JsonInput.Read<IosSummary>(utf8Json, options, EvidenceErrors.Invalid).Map(static s => (IosSummary?)s);

    // Malformed JSON has no schema here; the reader of the run's own kind then says what is wrong with it.
    private static string? SchemaOf(ReadOnlySpan<byte> utf8Json)
    {
        try
        {
            var reader = new Utf8JsonReader(utf8Json);
            using var document = JsonDocument.ParseValue(ref reader);
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("schema", out var schema) && schema.ValueKind == JsonValueKind.String ? schema.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Result<T> WrongSchema<T>(string found, string expected) =>
        EvidenceErrors.Invalid.With($"schema '{found}' is not '{expected}'");
}
