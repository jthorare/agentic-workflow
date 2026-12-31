using Aw.Sindri.Contracts.Workflows.Http;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>A drafted workshop file. Nothing is written yet.</summary>
/// <param name="Repo">The repo.</param>
/// <param name="Worktree">The checkout that was read.</param>
/// <param name="Hash">The hash of the drafted steps; the write names it.</param>
/// <param name="Exists">True when the checkout has a workshop file already.</param>
/// <param name="From">The files the steps come from.</param>
/// <param name="Notes">What a person checks before the write.</param>
/// <param name="Steps">The drafted steps.</param>
/// <param name="Routes">Previously verified routes and whether their sources still match.</param>
public sealed record DraftWorkshopResponse(
    string Repo,
    string Worktree,
    string Hash,
    bool Exists,
    IReadOnlyList<string> From,
    IReadOnlyList<string> Notes,
    IReadOnlyList<WorkshopStep> Steps,
    IReadOnlyList<LearnedRouteFact> Routes);
