namespace Aw.Sindri.Contracts.Workflows;

/// <summary>GET /sindri/workflows/templates: the templates, in the order the start screen shows them.</summary>
/// <param name="Templates">The templates.</param>
/// <param name="Starters">The templates a workflow can be made from by name; null from a Sindri that does not serve them.</param>
public sealed record WorkflowTemplateList(IReadOnlyList<WorkflowTemplateView> Templates, IReadOnlyList<WorkflowStarterView>? Starters = null);
