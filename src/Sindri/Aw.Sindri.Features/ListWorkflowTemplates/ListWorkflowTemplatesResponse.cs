namespace Aw.Sindri.Features.ListWorkflowTemplates;

/// <summary>The templates.</summary>
/// <param name="Templates">The templates, in the order the start screen shows them.</param>
/// <param name="Starters">The templates a workflow can be made from by name.</param>
internal sealed record ListWorkflowTemplatesResponse(IReadOnlyList<WorkflowTemplateView> Templates, IReadOnlyList<WorkflowStarterView> Starters);
