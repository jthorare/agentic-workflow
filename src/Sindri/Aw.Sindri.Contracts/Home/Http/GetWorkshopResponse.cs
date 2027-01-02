using Aw.Sindri.Contracts.Workflows.Http;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The steps of a checkout's workshop file.</summary>
/// <param name="Repo">The repo's name.</param>
/// <param name="Worktree">The checkout.</param>
/// <param name="Hash">The hash an approval names.</param>
/// <param name="Approved">Whether a person approved exactly these steps and settings files.</param>
/// <param name="Approval">The approval, or null.</param>
/// <param name="Commit">The worktree's current commit, or null.</param>
/// <param name="Doubt">Why its commits may come from somebody else, such as a fork, or null. With a doubt a yes counts for this worktree and this commit only.</param>
/// <param name="Steps">The steps, in order.</param>
/// <param name="SettingsFiles">The settings files the steps name.</param>
public sealed record GetWorkshopResponse(
    string Repo,
    string Worktree,
    string Hash,
    bool Approved,
    WorkshopApproval? Approval,
    string? Commit,
    string? Doubt,
    IReadOnlyList<WorkshopStep> Steps,
    IReadOnlyList<WorkshopSettingsView> SettingsFiles);
