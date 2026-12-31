using Aw.Workshop.Core;

namespace Aw.Workshop.Infrastructure;

/// <summary>The approvals file's shape.</summary>
/// <param name="Approvals">The approvals, oldest first.</param>
internal sealed record WorkshopApprovalsFile(IReadOnlyList<WorkshopApproval?> Approvals);
