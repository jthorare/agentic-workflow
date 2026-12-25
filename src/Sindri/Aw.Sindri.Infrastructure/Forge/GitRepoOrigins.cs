using Aw.Sindri.Core.Forge;
using Aw.Sindri.Infrastructure.Processes;

namespace Aw.Sindri.Infrastructure.Forge;

/// <summary><see cref="IRepoOrigins"/> from 'git -C path remote get-url origin', read as <see cref="GitForgeRepos.Parse"/> reads it.</summary>
/// <param name="runner">Runs git.</param>
internal sealed class GitRepoOrigins(IToolRunner runner) : IRepoOrigins
{
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(15);

    public PullRepo? Of(string path)
    {
        var run = runner.Run("git", ["-C", path, "remote", "get-url", "origin"], _timeout);
        return run.Outcome == ToolOutcome.Exited && run.ExitCode == 0 ? GitForgeRepos.Parse(run.Output.Trim()) : null;
    }
}
