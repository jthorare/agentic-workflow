using Aw.Kernel;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>A pass over '.claude/worktrees' with a fixed answer; it remembers how it was asked.</summary>
internal sealed class FixedLocalWorktrees(Result<LocalWorktreeSweep> answer) : ILocalWorktrees
{
    public List<(string? Repo, bool Apply)> Asked { get; } = [];

    public ValueTask<Result<LocalWorktreeSweep>> Sweep(string? repo, bool apply, CancellationToken cancellationToken)
    {
        Asked.Add((repo, apply));
        return ValueTask.FromResult(answer);
    }
}
