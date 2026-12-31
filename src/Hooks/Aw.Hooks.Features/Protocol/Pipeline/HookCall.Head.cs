namespace Aw.Hooks.Features.Protocol.Pipeline;

internal sealed partial class HookCall
{
    private async Task<string> CurrentBranch(string dir, string gitDir)
    {
        if (gitDir.Length > 0)
        {
            return await Git("--git-dir", Resolve(dir, gitDir), "branch", "--show-current").ConfigureAwait(false);
        }

        // A normal checkout at its root needs only HEAD. Let Git resolve subdirectories,
        // linked worktrees, symbolic ref chains, detached heads and environment overrides.
        if (Env("GIT_DIR").Length == 0 && Env("GIT_WORK_TREE").Length == 0
            && Files.Read(dir + "/.git/HEAD") is { } head && head.StartsWith("ref: refs/heads/", StringComparison.Ordinal))
        {
            var branch = head["ref: refs/heads/".Length..].TrimEnd();
            if (Tokens.OneOf(branch, "main", "master") || !Files.Exists(dir + "/.git/refs/heads/" + branch))
            {
                return branch;
            }
        }

        return await Git("-C", dir, "branch", "--show-current").ConfigureAwait(false);
    }
}
