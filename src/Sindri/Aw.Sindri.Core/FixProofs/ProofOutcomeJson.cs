using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>Reads and writes one comparison as a proof command prints it. A field nobody knows is ignored; a field of the wrong type is refused.</summary>
internal static class ProofOutcomeJson
{
    internal const int Depth = 16;

    private const string DefaultEvidence = "pack.json";

    /// <summary>Reads one comparison.</summary>
    /// <param name="element">The JSON object.</param>
    /// <returns>The comparison, or SND-PROOF-008 with the field that is wrong.</returns>
    internal static Result<ProofOutcome> Read(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return Bad("an outcome is a JSON object");
        }

        if (Kind(element) is not { } kind || Shape(element) is not { } shape || Improved(element) is not { } improved)
        {
            return Bad("'kind' is objective or subjective, 'shape' is metricDelta or invariant, and 'improved' is true or false");
        }

        var outcome = new ProofOutcome(
            Line(element, "headline"), Line(element, "metric"), Line(element, "before"), Line(element, "after"),
            Line(element, "delta"),
            Text(element, "evidenceRef") ?? DefaultEvidence, kind, shape, Text(element, "unit"), improved);
        return ProofOutcomeRules.Valid([outcome])
            ? outcome
            : Bad("an outcome needs headline, metric, before, after and (for a metricDelta) delta, each a short line of text");
    }

    /// <summary>Writes one comparison with every field spelled out.</summary>
    /// <param name="outcome">The comparison.</param>
    /// <returns>The JSON object.</returns>
    internal static JsonObject Write(ProofOutcome outcome)
    {
        var json = new JsonObject
        {
            ["headline"] = outcome.Headline,
            ["metric"] = outcome.Metric,
            ["before"] = outcome.Before,
            ["after"] = outcome.After,
            ["delta"] = outcome.Delta,
            ["evidenceRef"] = outcome.EvidenceRef,
            ["kind"] = outcome.Kind == ProofOutcomeKind.Objective ? "objective" : "subjective",
            ["shape"] = outcome.Shape == ProofOutcomeShape.Invariant ? "invariant" : "metricDelta",
            ["improved"] = outcome.Improved,
        };
        if (outcome.Unit is { } unit)
        {
            json["unit"] = unit;
        }

        return json;
    }

    /// <summary>Checks the comparisons together: at most eight, at least one objective, and no objective one that got worse.</summary>
    /// <param name="outcomes">The comparisons.</param>
    /// <returns>The same comparisons, SND-PROOF-009 when one got worse, or SND-PROOF-008.</returns>
    internal static Result<IReadOnlyList<ProofOutcome>> Checked(IReadOnlyList<ProofOutcome> outcomes)
    {
        if (!outcomes.Any(static o => o.Kind == ProofOutcomeKind.Objective))
        {
            return SindriErrors.ProofOutcomeMissing.With("The proof has no objective outcome (fix: print at least one before->after or invariant outcome)");
        }

        if (!ProofOutcomeRules.Valid(outcomes))
        {
            return Bad("a proof holds at most 8 outcomes");
        }

        return outcomes.FirstOrDefault(static o => o is { Kind: ProofOutcomeKind.Objective, Improved: false }) is { } worse
            ? SindriErrors.ProofCommandFailed.With($"'{worse.Metric}' got worse: {worse.Before} -> {worse.After}")
            : Results.Success(outcomes);
    }

    private static ProofOutcomeKind? Kind(JsonElement element) => Text(element, "kind") switch
    {
        null or "objective" => ProofOutcomeKind.Objective,
        "subjective" => ProofOutcomeKind.Subjective,
        _ => null,
    };

    private static ProofOutcomeShape? Shape(JsonElement element) => Text(element, "shape") switch
    {
        null or "metricDelta" => ProofOutcomeShape.MetricDelta,
        "invariant" => ProofOutcomeShape.Invariant,
        _ => null,
    };

    private static string Line(JsonElement element, string name) => Text(element, name) ?? string.Empty;

    private static string? Text(JsonElement element, string name) =>
        !element.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null ? null
        : value.ValueKind == JsonValueKind.String ? value.GetString() : "\0";   // why NUL: a number or an object is no line of text, so the rules refuse it

    private static bool? Improved(JsonElement element) =>
        !element.TryGetProperty("improved", out var value) ? true
        : value.ValueKind == JsonValueKind.True ? true
        : value.ValueKind == JsonValueKind.False ? false : null;

    private static Error Bad(string why) => SindriErrors.ProofOutcomeMissing.With("The proof has an outcome that can't be read: " + why);
}
