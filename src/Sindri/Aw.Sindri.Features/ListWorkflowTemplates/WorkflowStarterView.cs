namespace Aw.Sindri.Features.ListWorkflowTemplates;

/// <summary>One starter template 'wf create --template' accepts.</summary>
/// <param name="Name">The name to create from.</param>
/// <param name="Title">What a picker shows.</param>
/// <param name="Description">What it does.</param>
internal sealed record WorkflowStarterView(string Name, string Title, string Description);
