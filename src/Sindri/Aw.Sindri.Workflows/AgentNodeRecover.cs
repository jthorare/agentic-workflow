namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>What 'RecoverAgentNode' is given (PR 7): the node run and where its session wrote.</summary>
/// <param name="Node">The node run.</param>
/// <param name="Worktree">The launch's worktree: where outputs are read from when <paramref name="RunDirectory"/> is null.</param>
/// <param name="RunDirectory">The node run's directory (AgentLaunched.RunDirectory); the output folder is .sindri-out under it.</param>
/// <param name="Launch">The id of the launch whose session wrote there, or null when it is not known.</param>
/// <param name="Finished">Whether the session is on record as ended by itself with exit code 0: only then does a kept report without outputs count.</param>
internal sealed record AgentNodeRecover(AgentNodeRef Node, string Worktree, string? RunDirectory, string? Launch = null, bool Finished = false)
{
    /// <summary>Where the output folder is: the run directory, else the worktree.</summary>
    public string Root => RunDirectory ?? Worktree;
}
