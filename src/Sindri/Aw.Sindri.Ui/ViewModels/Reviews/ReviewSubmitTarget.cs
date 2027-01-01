namespace Aw.Sindri.Ui.ViewModels.Reviews;

/// <summary>The pull request on screen, as a review of it is sent.</summary>
/// <param name="Api">Sindri's address.</param>
/// <param name="Repo">owner/name.</param>
/// <param name="Number">The number.</param>
/// <param name="Head">The commit on screen.</param>
/// <param name="Sha7">Its short form.</param>
internal sealed record ReviewSubmitTarget(Uri Api, string Repo, int Number, string Head, string Sha7);
