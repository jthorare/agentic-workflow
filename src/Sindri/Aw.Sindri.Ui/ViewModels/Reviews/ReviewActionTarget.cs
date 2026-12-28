namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The PR a custom review button acts on (#5525 R3).</summary>
/// <param name="Api">The API's base URL.</param>
/// <param name="Repo">owner/name.</param>
/// <param name="Number">The PR number.</param>
/// <param name="Url">The PR's address.</param>
/// <param name="Head">The head branch.</param>
/// <param name="Base">The base branch.</param>
internal sealed record ReviewActionTarget(Uri Api, string Repo, int Number, string Url, string Head, string Base);
