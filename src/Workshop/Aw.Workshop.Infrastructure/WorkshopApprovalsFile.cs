using Aw.Workshop.Core;

namespace Aw.Workshop.Infrastructure;

/// <summary>The approvals file's shape.</summary>
/// <param name="Approvals">The approvals, oldest first.</param>
/// <param name="Steps">The approved steps by their hash.</param>
internal sealed record WorkshopApprovalsFile(IReadOnlyList<WorkshopApproval?> Approvals, IReadOnlyList<WorkshopKeptSteps?>? Steps = null);
