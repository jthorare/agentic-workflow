using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Features.GetWorkshop;

/// <summary>The steps of a checkout's workshop file.</summary>
/// <param name="Repo">The repo's name.</param>
/// <param name="Worktree">The checkout.</param>
/// <param name="Hash">The hash an approval names.</param>
/// <param name="Approved">Whether a person approved exactly these steps and settings files.</param>
/// <param name="Approval">The approval, or null.</param>
/// <param name="Steps">The steps, in order.</param>
/// <param name="SettingsFiles">The settings files the steps name.</param>
internal sealed record GetWorkshopResponse(string Repo, string Worktree, string Hash, bool Approved, WorkshopApproval? Approval, IReadOnlyList<WorkshopStep> Steps, IReadOnlyList<WorkshopSettingsView> SettingsFiles);
