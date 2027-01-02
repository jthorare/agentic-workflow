using System.Globalization;
using System.Text.Json.Nodes;

namespace Aw.Hooks.Features.Protocol.Pipeline;

/// <summary>What done-gate sends with a stop that claims nothing: the brief as text, and how much the checkout changed.</summary>
internal sealed partial class HookCall
{
    private static readonly (string Field, string Label)[] _briefFields =
        [("goal", "Goal: "), ("acceptanceCriteria", "Acceptance criteria: "), ("proofCommand", "Proof command: ")];

    private static string BriefText(JsonObject? row) => (row?["brief"] ?? row) is JsonObject brief
        ? string.Join('\n', _briefFields.Where(f => Field(brief, f.Field).Length > 0).Select(f => f.Label + Field(brief, f.Field)))
        : "";

    // Against the merge base with origin/main when there is one (so a committed branch still counts as its full size), else HEAD, plus the lines of up to
    // 50 untracked files, which numstat never sees. Null when the payload names no checkout.
    private async Task<int?> DiffLines()
    {
        if (string.IsNullOrEmpty(_event.WorkingDirectory))
        {
            return null;
        }

        var mergeBase = await Git("merge-base", "HEAD", "origin/main").ConfigureAwait(false);
        var diff = await Run("git", ["--no-optional-locks", "diff", "--numstat", mergeBase.Length > 0 ? mergeBase : "HEAD"]).ConfigureAwait(false);
        if (diff.ExitCode != 0 || diff.TimedOut)
        {
            return null;
        }

        var tracked = diff.Stdout.Split('\n').SelectMany(static line => line.Split('\t').Take(2))
            .Sum(static n => int.TryParse(n, NumberStyles.None, CultureInfo.InvariantCulture, out var lines) ? lines : 0);
        var untracked = await Git("ls-files", "--others", "--exclude-standard").ConfigureAwait(false);
        return tracked + untracked.Split('\n', StringSplitOptions.RemoveEmptyEntries).Take(50)
            .Sum(file => (Files.Read(Path.Combine(Cwd, file)) ?? "").Count(static c => c == '\n'));
    }
}
