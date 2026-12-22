using Aw.Kernel;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>
/// Removes the pre-push hook an earlier Sindri installed, which refused every agent Step's push with SND-LAUNCH-023 whatever the profile allowed. Steps push with the owner's own GitHub login, and a
/// push git rejects keeps the local commit and shows git's reason. A hook that isn't Sindri's is never touched.
/// </summary>
internal static class PrePushGuard
{
    private const string Marker = "# aw-sindri pre-push guard (LN-LCH1)";

    /// <summary>Deletes the old guard from the hooks directory git resolves for <paramref name="workDir"/>; anything else is left alone.</summary>
    /// <param name="workDir">The Step's working directory.</param>
    /// <param name="cancellationToken">Cancels the git query.</param>
    /// <returns>A task.</returns>
    internal static async ValueTask Remove(string workDir, CancellationToken cancellationToken)
    {
        if (await ViewerProcess.Output("git", ["-C", workDir, "rev-parse", "--git-path", "hooks"], cancellationToken).ConfigureAwait(false) is not { Length: > 0 } hooks)
        {
            return;
        }

        var hook = Path.Combine(Path.GetFullPath(hooks, workDir), "pre-push");
        try
        {
            if (File.Exists(hook) && (await File.ReadAllTextAsync(hook, cancellationToken).ConfigureAwait(false)).Contains(Marker, StringComparison.Ordinal))
            {
                File.Delete(hook);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // why: the launch goes on; a hook that can't be removed still refuses the push and names itself
        }
    }
}
