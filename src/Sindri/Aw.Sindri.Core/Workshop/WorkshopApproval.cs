namespace Aw.Sindri.Core.Workshop;

/// <summary>A person's yes to exactly these steps in this repo.</summary>
/// <param name="Repo">The repo's name in the profile.</param>
/// <param name="Root">The repo's folder, its main checkout with links resolved: the same name for another folder needs a new yes.</param>
/// <param name="Hash">The hash of the steps (<see cref="WorkshopPlan.Hash"/>).</param>
/// <param name="At">When.</param>
/// <param name="By">The actor who said it.</param>
public sealed record WorkshopApproval(string Repo, string Root, string Hash, DateTimeOffset At, string By);
