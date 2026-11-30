using Aw.Meta.Core.Worktrees;
using Aw.Meta.Features.WorktreeKeep;

namespace Aw.Meta.Host.Commands;

/// <summary>The 'worktree-keep' command: locks one worktree with a reason so no sweep removes it, or releases it. Exit 0, 2 when the path is refused.</summary>
internal static class WorktreeKeepCommand
{
    internal static CommandEntry Entry { get; } = new(
        "worktree-keep",
        new CommandSpec("worktree-keep <path> (--reason <text> | --release) [--json]", [], ["reason"], ["release"], Positionals: 1) { FreeText = ["reason"] },
        NeedsConfig: true,
        static context => CommandOutput.Call<KeepWorktreeRequest, KeepWorktreeResponse>(
            context,
            new KeepWorktreeRequest(Absolute(context.Line.Positional(0)), context.Line["reason"], context.Line.Has("release")),
            Text));

    // A lane names its tree as "." or a relative path; git lists absolute ones.
    private static string Absolute(string path) => string.IsNullOrWhiteSpace(path) || path.Contains('\0', StringComparison.Ordinal) ? path : Path.GetFullPath(path);

    private static string Text(KeepWorktreeResponse response)
    {
        if (!response.Kept)
        {
            return response.WasKept ? $"released: {response.Path}" : $"released: {response.Path} (was not kept)";
        }

        if (response.WasKept && string.Equals(response.PreviousReason, response.Reason, StringComparison.Ordinal))
        {
            return $"kept: {response.Path} ({response.Reason}); unchanged";
        }

        var replaced = !response.WasKept ? string.Empty : response.PreviousReason is { } old ? $"; replaced \"{LockReasonText.OneLine(old)}\"" : "; replaced a lock with no reason";
        return $"kept: {response.Path} ({response.Reason}){replaced}";
    }
}
