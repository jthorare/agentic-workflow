using System.Globalization;
using System.Text.Json;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Infrastructure.Reviews;

/// <summary>
/// The review skill's file, <c language="text">&lt;state&gt;/&lt;owner&gt;-&lt;repo&gt;/reviews/&lt;number&gt;.json</c> (skills/_shared/review-file.md). A name that fails GitHub's rules never builds a path.
/// A file that can't be read or parsed is no review: the agent may be writing it.
/// </summary>
/// <param name="stateDirectory">The toolkit's state folder.</param>
internal sealed class FileReviewFindings(string stateDirectory) : IReviewFindings
{
    private static readonly string[] _severities = ["blocking", "issue", "suggestion", "nit"];

    public ReviewFindings? Read(ReviewPullRef pull)
    {
        ArgumentNullException.ThrowIfNull(pull);
        if (!pull.IsValid)
        {
            return null;
        }

        var file = Path.Combine(stateDirectory, pull.Owner + "-" + pull.Repo, "reviews", pull.Number.ToString(CultureInfo.InvariantCulture) + ".json");
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(file));
            return Parse(document.RootElement);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static ReviewFindings Parse(JsonElement root)
    {
        var found = Each(root, "reviewers").SelectMany(static r => Each(r, "issues")).Where(static i => !IsAddressed(i)).Select(Finding);
        return new ReviewFindings(Text(root, "last_reviewed_sha") ?? Text(root, "commit_sha"), [.. found.OrderBy(static f => Rank(f.Severity))]);
    }

    private static ReviewFinding Finding(JsonElement issue) =>
        new(Text(issue, "severity") ?? "issue", Text(issue, "path"), Line(issue), Text(issue, "summary") ?? string.Empty, Text(issue, "body") ?? string.Empty);

    private static IEnumerable<JsonElement> Each(JsonElement from, string name) =>
        from.ValueKind == JsonValueKind.Object && from.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Array ? value.EnumerateArray() : [];

    private static string? Text(JsonElement from, string name) =>
        from.ValueKind == JsonValueKind.Object && from.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int? Line(JsonElement issue) =>
        issue.ValueKind == JsonValueKind.Object && issue.TryGetProperty("line", out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var line) ? line : null;

    private static bool IsAddressed(JsonElement issue) =>
        issue.ValueKind == JsonValueKind.Object && issue.TryGetProperty("addressed", out var value) && value.ValueKind == JsonValueKind.True;

    private static int Rank(string severity)
    {
        var at = System.Array.IndexOf(_severities, severity);
        return at < 0 ? _severities.Length : at;
    }
}
