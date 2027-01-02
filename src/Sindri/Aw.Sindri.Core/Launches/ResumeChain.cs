using Aw.Sindri.Core.Ids;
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

    /// <summary>
    /// The step's own launch of the conversation <paramref name="ended"/> goes on with: a resume keeps the session id and records no step. 'Known' is
    /// false when the launch that opened the conversation is not in the history and a launch of it ran in a run's worktree.
    /// </summary>
    /// <param name="ended">The ended launch to be resumed.</param>
    /// <param name="history">The launches of its item.</param>
    /// <returns>The step's launch, if it can be told, and whether the conversation's origin is known.</returns>
    public static (LaunchRow? Step, bool Known) Origin(LaunchRow ended, IReadOnlyList<LaunchRow> history)
    {
        ArgumentNullException.ThrowIfNull(ended);
        ArgumentNullException.ThrowIfNull(history);
        if (ended.ResumableId is not { } session)
        {
            return (null, true);   // there is nothing to resume, which is refused below
        }

        var conversation = history.Where(row => row.ResumableId == session).ToList();
        var step = StepRow(ended, history).Step   // the chain holds across a new session id; the id holds where a resume names no earlier launch
            ?? (ended.Mode == LaunchMode.Open ? null : conversation.Where(static row => row.Step.Run is not null || row.Step.State is not null || row.Step.Instance is not null).MaxBy(static row => row.RequestedAt));
        return (step, step is not null || conversation.Exists(static row => row.Mode == LaunchMode.Open) || !conversation.Exists(InARunsFolder));
    }

    // a run's worktree is 'wf-…' or 'sindri-…'; 'sindri-open-…' is a person's own
    private static bool InARunsFolder(LaunchRow row) =>
        row.Folder is { } folder && (folder.Contains("/.claude/worktrees/wf-", StringComparison.Ordinal)
            || (folder.Contains("/.claude/worktrees/sindri-", StringComparison.Ordinal) && !folder.Contains("/.claude/worktrees/sindri-open-", StringComparison.Ordinal)));

    /// <summary>Whether <paramref name="launch"/>'s conversation is a workflow step's, or may be one: a card's own agent never takes its place.</summary>
    /// <param name="launch">A launch of the conversation.</param>
    /// <param name="history">The launches of all items.</param>
    /// <returns>True when it is.</returns>
    public static bool OfAStep(LaunchRow launch, IReadOnlyList<LaunchRow> history)
    {
        ArgumentNullException.ThrowIfNull(launch);
        ArgumentNullException.ThrowIfNull(history);
        var (own, whole) = StepRow(launch, history);   // why: first, so a step's own launch counts also when it has no session id
        if (own is not null || !whole)
        {
            return true;
        }

        var (step, known) = Origin(launch, [.. history.Where(row => row.Item == launch.Item)]);
        return step is not null || !known;
    }
}
