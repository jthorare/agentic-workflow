using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Aw.Kernel;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>Reads the samples one run of a benchmark printed.</summary>
public static class BenchmarkSampleLines
{
    /// <summary>What a sample line starts with.</summary>
    public const string Marker = "SINDRI_PROOF_SAMPLE_JSON:";

    private const int MaxSamples = 8;

    /// <summary>Reads the sample lines.</summary>
    /// <param name="stdout">What the run printed.</param>
    /// <returns>1 to 8 samples with a name each, or SND-PROOF-011.</returns>
    public static Result<IReadOnlyList<ProofBenchmarkSample>> Read(string stdout)
    {
        ArgumentNullException.ThrowIfNull(stdout);
        List<ProofBenchmarkSample> samples = [];
        foreach (var line in stdout.AsSpan().EnumerateLines())
        {
            var text = line.Trim();
            if (!text.StartsWith(Marker, StringComparison.Ordinal))
            {
                continue;
            }

            if (One(text[Marker.Length..].ToString()) is not { } sample || samples.Count == MaxSamples || samples.Exists(s => s.Metric == sample.Metric))
            {
                return Bad();
            }

            samples.Add(sample);
        }

        return samples.Count == 0 ? Bad() : Results.Success<IReadOnlyList<ProofBenchmarkSample>>(samples);
    }

    private static ProofBenchmarkSample? One(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = ProofOutcomeJson.Depth });
            return document.RootElement is { ValueKind: JsonValueKind.Object } root ? Sample(root) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static ProofBenchmarkSample? Sample(JsonElement root)
    {
        var (metric, unit, headline) = (Text(root, "metric"), Text(root, "unit"), Text(root, "headline"));
        return IsMetric(metric) && LowerIsBetter(root) is { } lower && Value(root) is { } value
            && (unit is null or { Length: > 0 and <= 16 }) && (headline is null or { Length: > 0 and <= 140 })
                ? new ProofBenchmarkSample(metric, value, lower, unit, headline ?? metric)
                : null;
    }

    private static bool IsMetric([NotNullWhen(true)] string? name) =>
        name is { Length: > 0 and <= 64 } && name.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');

    private static bool? LowerIsBetter(JsonElement root)
    {
        var said = Text(root, "direction");
        return string.Equals(said, "lowerIsBetter", StringComparison.Ordinal) ? true
            : string.Equals(said, "higherIsBetter", StringComparison.Ordinal) ? false
            : null;
    }

    private static double? Value(JsonElement root) =>
        root.TryGetProperty("value", out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) && double.IsFinite(number)
            ? number
            : null;

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static Error Bad() => SindriErrors.ProofToolError.With(
        $"A run of the benchmark printed no samples that can be used (fix: print 1 to 8 lines that start with {Marker}, "
            + "each with a metric of its own, a value and a direction)");
}
