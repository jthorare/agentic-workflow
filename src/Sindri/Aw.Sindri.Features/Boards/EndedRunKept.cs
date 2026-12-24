namespace Aw.Sindri.Features.Boards;

/// <summary>Why each worktree of a workflow run stayed in the last pass of <see cref="EndedRunTrees"/> (issue 6199). One per process; 'worktree list' shows it.</summary>
internal sealed class EndedRunKept
{
    private volatile IReadOnlyDictionary<string, string> _reasons = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>Takes the reasons of a pass, in place of the last one's.</summary>
    /// <param name="reasons">Each tree's real path and why it stayed.</param>
    internal void Replace(IReadOnlyDictionary<string, string> reasons) => _reasons = reasons;

    /// <summary>Why a tree stayed.</summary>
    /// <param name="path">The tree's real path.</param>
    /// <returns>The reason, or null when the last pass had none for it.</returns>
    internal string? For(string path) => _reasons.GetValueOrDefault(path);
}
