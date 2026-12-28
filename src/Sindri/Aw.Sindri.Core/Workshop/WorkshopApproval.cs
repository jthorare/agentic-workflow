namespace Aw.Sindri.Core.Workshop;

/// <summary>A person's yes to exactly these steps in this repo.</summary>
/// <param name="Repo">The repo's name in the profile.</param>
/// <param name="Hash">The hash of the steps (<see cref="WorkshopPlan.Hash"/>).</param>
/// <param name="At">When.</param>
/// <param name="By">The actor who said it.</param>
public sealed record WorkshopApproval(string Repo, string Hash, DateTimeOffset At, string By);
