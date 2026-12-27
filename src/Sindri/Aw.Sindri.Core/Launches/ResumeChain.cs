using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Core.Launches;

/// <summary>What a resume takes from the launches before it.</summary>
public static class ResumeChain
{
    /// <summary>The row of the workflow step a conversation began with, found back over its resumes (a resumed row has no step of its own).</summary>
    /// <param name="launch">The newest launch of the conversation.</param>
    /// <param name="history">Launches that hold the earlier ones.</param>
    /// <returns>The step's row or null; 'Whole' is false when an earlier launch is not in <paramref name="history"/>.</returns>
    public static (LaunchRow? Step, bool Whole) StepRow(LaunchRow launch, IReadOnlyList<LaunchRow> history)
    {
        ArgumentNullException.ThrowIfNull(launch);
        ArgumentNullException.ThrowIfNull(history);
        var at = launch;
        var seen = new HashSet<LaunchId>();
        while (seen.Add(at.Id))
        {
            if (IsStep(at))
            {
                return (at, true);
            }

            if (at.Resumes is not { } earlier)
            {
                return (null, true);
            }

            if (history.FirstOrDefault(row => row.Id == earlier) is not { } found)
            {
                break;
            }

            at = found;
        }

        return (null, false);
    }

    /// <summary>The path of the repo whose worktree <paramref name="folder"/> is, or null.</summary>
    /// <param name="folder">The folder a launch ran in.</param>
    /// <param name="repos">The repos of the profile.</param>
    /// <returns>The repo's path.</returns>
    public static string? RepoOfFolder(string? folder, IReadOnlyList<RepoEntry>? repos) =>
        folder is null ? null : repos?.FirstOrDefault(r => folder.StartsWith(r.Path.TrimEnd('/') + "/.claude/worktrees/", StringComparison.Ordinal))?.Path;

    private static bool IsStep(LaunchRow row) => row.Step.Run is not null || row.Step.State is not null || row.Step.Instance is not null;
}
