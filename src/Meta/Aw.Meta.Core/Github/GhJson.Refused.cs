using System.Text.Json;

namespace Aw.Meta.Core.Github;

// Check runs and their annotations.
public static partial class GhJson
{
    // GitHub's own words on a job it would not run for billing or quota: "The job was not started because recent account payments have failed or your spending limit needs to be increased."
    private const string NotStartedText = "job was not started because";

    /// <summary>The failed runs of "gh api .../commits/{sha}/check-runs", or null when the answer is not that or holds only part of them.</summary>
    /// <param name="json">The answer.</param>
    /// <returns>Id and name of each failed run.</returns>
    public static IReadOnlyList<(long Id, string Name)>? FailedCheckRuns(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object && root.TryGetProperty("check_runs", out var runs) && runs.ValueKind == JsonValueKind.Array
                && Whole(root, "total_count") is { } total && total <= runs.GetArrayLength()
                ? [.. runs.EnumerateArray()
                    .Where(run => string.Equals(Text(run, "conclusion"), "failure", StringComparison.Ordinal))
                    .Select(run => (run.TryGetProperty("id", out var id) && id.TryGetInt64(out var number) ? number : 0, Text(run, "name")))]
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Whether a check run's annotations say GitHub never started its job.</summary>
    /// <param name="json">The answer of "gh api .../check-runs/{id}/annotations".</param>
    /// <returns>Whether one says so.</returns>
    public static bool SaysNotStarted(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Array
                && document.RootElement.EnumerateArray().Any(note => note.ValueKind == JsonValueKind.Object && Text(note, "message").Contains(NotStartedText, StringComparison.OrdinalIgnoreCase));
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
