using System.Globalization;

namespace Aw.Architecture.Tests;

/// <summary>Keep replay decisions next to the Temporal commands that depend on them.</summary>
[Trait("Lane", "integration")]
public sealed class WorkflowPatchAuditTests
{
    [Fact]
    public void Every_Workflow_Patched_call_has_removeAfter_date()
    {
        var root = Path.Combine(Solution.RepoRoot, "src", "Sindri", "Aw.Sindri.Workflows");
        var missing = new List<string>();
        foreach (var file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            var previous = string.Empty;
            var number = 0;
            foreach (var line in File.ReadLines(file))
            {
                number++;
                if ((line.Contains("Workflow.Patched(", StringComparison.Ordinal) || line.Contains("Workflow.DeprecatePatch(", StringComparison.Ordinal))
                    && !HasReviewDate(previous))
                {
                    missing.Add(string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(file)}:{number}"));
                }

                previous = line.Trim();
            }
        }

        Assert.True(missing.Count == 0, "Add // @removeAfter YYYY-MM-DD: <replay reason> above each patch: " + string.Join(", ", missing));
    }

    private static bool HasReviewDate(string comment)
    {
        const string prefix = "// @removeAfter ";
        return comment.StartsWith(prefix, StringComparison.Ordinal)
            && comment.Length > prefix.Length + 12
            && DateOnly.TryParseExact(comment.AsSpan(prefix.Length, 10), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
            && comment.AsSpan(prefix.Length + 10).StartsWith(": ", StringComparison.Ordinal)
            && !string.IsNullOrWhiteSpace(comment[(prefix.Length + 12)..]);
    }
}
