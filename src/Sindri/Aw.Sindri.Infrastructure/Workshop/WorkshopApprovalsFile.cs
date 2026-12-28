using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>The approvals file's shape.</summary>
/// <param name="Approvals">The approvals, oldest first.</param>
internal sealed record WorkshopApprovalsFile(IReadOnlyList<WorkshopApproval?> Approvals);
