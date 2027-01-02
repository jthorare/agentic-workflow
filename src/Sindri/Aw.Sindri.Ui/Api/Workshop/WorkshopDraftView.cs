namespace Aw.Sindri.Ui.Api.Workshop;

/// <summary>A workshop file that Sindri drafted from the repo's own files; nothing is written.</summary>
/// <param name="Repo">The repo.</param>
/// <param name="Worktree">The checkout that was read.</param>
/// <param name="Hash">The hash of the drafted steps; the write names it.</param>
/// <param name="Exists">True when the checkout has a workshop file already.</param>
/// <param name="From">The files the steps come from.</param>
/// <param name="Notes">What a person checks before the write.</param>
/// <param name="Steps">The drafted steps.</param>
internal sealed record WorkshopDraftView(
    string Repo,
    string Worktree,
    string Hash,
    bool Exists,
    IReadOnlyList<string> From,
    IReadOnlyList<string> Notes,
    IReadOnlyList<WorkshopStepView> Steps);
