using System.Text.Json;
using Aw.Meta.Core.Events;

namespace Aw.Meta.Features.ProblemSync;

/// <summary>Reads the retry guard's state file (docs/hooks/retry-guard.md): only the fields meta needs, never error text. Fields it does not know are ignored.</summary>
internal static class GuardFile
{
    private const int SupportedVersion = 1;

    /// <param name="text">The file text.</param>
    /// <param name="label">What the warning calls the file: "retry guard state file" or "&lt;producer&gt; problem feed file".</param>
    internal static GuardParse Parse(string text, string label = "retry guard state file")
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return new GuardParse(Snapshot: null, $"the {label} is not a JSON object");
            }

            if (!root.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number) || number != SupportedVersion)
            {
                return new GuardParse(Snapshot: null, $"the {label} has a version aw-meta does not read (expected 1)");
            }

            // The guard always writes "problems", empty when nothing is open. Without it the file is not the guard's: reading it as
            // "nothing open" would resolve every remembered problem.
            if (!root.TryGetProperty("problems", out var problems) || problems.ValueKind != JsonValueKind.Object)
            {
                return new GuardParse(Snapshot: null, $"the {label} has no problems object");
            }

            return new GuardParse(new GuardSnapshot(Problems(problems), Overrides(root)), Problem: null);
        }
        catch (JsonException)
        {
            return new GuardParse(Snapshot: null, $"the {label} is not valid JSON");
        }
    }

    private static List<ProblemFacts> Problems(JsonElement problems)
    {
        var merged = new SortedDictionary<string, ProblemFacts>(StringComparer.Ordinal);
        foreach (var entry in problems.EnumerateObject().OrderBy(static e => e.Name, StringComparer.Ordinal))
        {
            var value = entry.Value;
            if (value.ValueKind != JsonValueKind.Object || Text(value, "key") is not { Length: > 0 } key)
            {
                continue;
            }

            var fact = new ProblemFacts(key, Text(value, "kind"), Text(value, "resource"), Text(value, "tool"), Count(value, "failures") ?? 0, Count(value, "denies") ?? 0, Count(value, "advisories") ?? 0, Count(value, "distinctErrors"));
            merged[key] = merged.TryGetValue(key, out var first) ? Merge(first, fact) : fact;
        }

        return [.. merged.Values];
    }

    private static ProblemFacts Merge(ProblemFacts first, ProblemFacts next) =>
        first with
        {
            Failures = first.Failures + next.Failures,
            Denies = first.Denies + next.Denies,
            Advisories = first.Advisories + next.Advisories,
            DistinctErrors = first.DistinctErrors is null ? next.DistinctErrors : next.DistinctErrors is null ? first.DistinctErrors : Math.Max(first.DistinctErrors.Value, next.DistinctErrors.Value),
        };

    private static List<OverrideFacts> Overrides(JsonElement root)
    {
        var overrides = new List<OverrideFacts>();
        if (!root.TryGetProperty("overrides", out var array) || array.ValueKind != JsonValueKind.Array)
        {
            return overrides;
        }

        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.Object && Text(item, "hash") is { Length: > 0 } hash && Text(item, "at") is { Length: > 0 } at)
            {
                overrides.Add(new OverrideFacts(hash, Text(item, "kind"), Text(item, "reason"), at));
            }
        }

        return overrides;
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : string.Empty;

    private static int? Count(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number) && number >= 0 ? number : null;
}
