namespace Aw.Sindri.Core.Boards;

/// <summary>Current workflow state checked against a binding's pinned revision and spec hash (issue 5248).</summary>
/// <param name="ActiveRevision">The workflow's currently active revision, or null if deleted/inactive.</param>
/// <param name="ActiveSpecHash">Canonical spec hash of the active revision, or null if inactive.</param>
public sealed record BoardBindingWorkflowState(int? ActiveRevision, string? ActiveSpecHash);
