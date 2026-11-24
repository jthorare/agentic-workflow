using System.Text.Json;

namespace Aw.Meta.Features.ProblemSync;

/// <summary>The outcome of reading a state file: the snapshot, or why the file cannot be used.</summary>
/// <param name="Snapshot">What the file says; null when it cannot be used.</param>
/// <param name="Problem">Why it cannot be used; null when it can.</param>
internal sealed record GuardParse(GuardSnapshot? Snapshot, string? Problem);

/// <summary>Reads the retry guard's state file (docs/hooks/retry-guard.md): only the fields meta needs, never error text. Fields it does not know are ignored.</summary>
internal static class GuardFile
{
    private const int SupportedVersion = 1;

    internal static GuardParse Parse(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return new GuardParse(null, "the retry guard state file is not a JSON object");
            }

            if (!root.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number) || number != SupportedVersion)
            {
                return new GuardParse(null, "the retry guard state file has a version aw-meta does not read (expected 1)");
            }

            return new GuardParse(new GuardSnapshot(Problems(root), Overrides(root)), null);
        }
        catch (JsonException)
        {
            return new GuardParse(null, "the retry guard state file is not valid JSON");
        }
    }

    private static List<ProblemFacts> Problems(JsonElement root)
    {
        var merged = new SortedDictionary<string, ProblemFacts>(StringComparer.Ordinal);
        if (!root.TryGetProperty("problems", out var problems) || problems.ValueKind != JsonValueKind.Object)
        {
            return [];
        }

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
