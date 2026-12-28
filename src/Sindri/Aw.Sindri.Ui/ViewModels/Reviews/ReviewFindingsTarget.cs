namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The pull request a page's findings belong to.</summary>
/// <param name="Repo">"owner/name".</param>
/// <param name="Number">The PR number.</param>
/// <param name="Pull">Its link.</param>
/// <param name="Head">The head on screen.</param>
internal sealed record ReviewFindingsTarget(string Repo, int Number, string Pull, string Head);
