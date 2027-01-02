using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Forge;

namespace Aw.Sindri.Infrastructure.Forge;

/// <summary>
/// <see cref="IForgeRepos"/> from the workspace's 'origin' remote ('git -C workspace remote get-url origin'), as an https, ssh:// or scp-style url
/// ('https://github.com/owner/name.git', 'git@github.com:owner/name.git').
/// </summary>
/// <param name="runner">Runs git.</param>
/// <param name="forge">The effective forge configuration: explicit 'workflow.forge.hosts' or the connected GitHub fallback.</param>
internal sealed class GitForgeRepos(IToolRunner runner, EffectiveForge forge) : IForgeRepos
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(15);

    public async ValueTask<Result<PullRepo>> OfWorkspace(string workspace, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        var run = runner.Run("git", ["-C", workspace, "remote", "get-url", "origin"], _timeout, options: null, cancellationToken);
        if (run.Outcome != ToolOutcome.Exited || run.ExitCode != 0 || RemoteUrls.Repo(run.Output.Trim()) is not { } repo)
        {
            return SindriErrors.NoForge.With($"{workspace} has no 'origin' remote that names a forge repository (fix: git remote add origin <url>)");
        }

        var effective = await forge.Current(cancellationToken).ConfigureAwait(false);
        if (effective.IsError)
        {
            return effective.Error;
        }

        var hosts = effective.Value?.Hosts ?? [];
        return hosts.Contains(repo.Host, StringComparer.OrdinalIgnoreCase)
            ? repo
            : SindriErrors.ForgeRefused.With($"{repo.Host} is not on the profile's workflow.forge.hosts (fix: add it)");
    }
}
