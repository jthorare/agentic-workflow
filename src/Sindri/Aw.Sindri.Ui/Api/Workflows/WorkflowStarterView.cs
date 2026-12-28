namespace Aw.Sindri.Ui.Api.Workflows;

/// <summary>One starter template Sindri can make a workflow from.</summary>
/// <param name="Name">The name to create from.</param>
/// <param name="Title">What the picker shows.</param>
/// <param name="Description">What it does.</param>
internal sealed record WorkflowStarterView(string Name, string Title, string Description);
