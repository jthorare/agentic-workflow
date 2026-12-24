namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The review page showed a PR (#5525 R2).</summary>
/// <param name="repo">owner/name.</param>
/// <param name="number">The PR number.</param>
/// <param name="headSha">The head commit the page showed.</param>
internal sealed class ReviewOpenedEventArgs(string repo, int number, string headSha) : EventArgs
{
    /// <summary>owner/name.</summary>
    public string Repo { get; } = repo;

    /// <summary>The PR number.</summary>
    public int Number { get; } = number;

    /// <summary>The head commit the page showed.</summary>
    public string HeadSha { get; } = headSha;
}
