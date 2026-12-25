namespace Aw.Sindri.Core.Launch;

/// <summary>Says which folders the path outputs of a skill launch may lie in (issue 4967).</summary>
public interface ISkillResultFolders
{
    /// <summary>The folders of one launch.</summary>
    /// <param name="repoPath">The repo checkout, whose origin names the skill's folders.</param>
    /// <param name="workFolder">The launch's worktree, or the checkout when it has none.</param>
    /// <param name="runDirectory">The launch's run directory.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The folders.</returns>
    public ValueTask<IReadOnlyList<string>> For(string repoPath, string workFolder, string runDirectory, CancellationToken cancellationToken);
}
