namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The pull request to open next.</summary>
/// <param name="repo">owner/name.</param>
/// <param name="number">The PR number.</param>
internal sealed class ReviewNextEventArgs(string repo, int number) : EventArgs
{
    /// <summary>owner/name.</summary>
    public string Repo { get; } = repo;

    /// <summary>The PR number.</summary>
    public int Number { get; } = number;
}
