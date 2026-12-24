using Aw.Sindri.Core.Ids;
using Aw.Kernel;

namespace Aw.Sindri.Core.Profile;

/// <summary>The checks of the 'worktrees:' block: the strategy is one Sindri knows, and the root is an absolute or '~/' folder with no '..' part.</summary>
internal static class WorktreeRules
{
    internal static Error? Check(WorktreeSettings? worktrees)
    {
        if (worktrees?.Strategy is { } strategy && strategy is not (WorktreeSettings.GitWorktree or WorktreeSettings.Clove))
        {
            return Invalid("worktrees.strategy", $"'{strategy}' is not {WorktreeSettings.GitWorktree} or {WorktreeSettings.Clove}");
        }

        if (worktrees?.KeepAfterRun is { } wait && !RecipeDuration.TryFrom(wait, out _))
        {
            return Invalid("worktrees.keep_after_run", $"'{wait}' is not a duration ('90m', '24h', '2d')");
        }

        return worktrees?.Root is { } root && !IsRoot(root)
            ? Invalid("worktrees.root", "must be an absolute folder or one starting with '~/', with no '..' part and no control characters")
            : null;
    }

    private static bool IsRoot(string root) =>
        (root.StartsWith('/') || root.StartsWith("~/", StringComparison.Ordinal)) && !root.Any(char.IsControl)
        && !root.Split('/').Any(static s => string.Equals(s, "..", StringComparison.Ordinal));

    private static Error Invalid(string keyPath, string problem) => SindriErrors.ProfileInvalid.With($"{keyPath}: {problem}");
}
