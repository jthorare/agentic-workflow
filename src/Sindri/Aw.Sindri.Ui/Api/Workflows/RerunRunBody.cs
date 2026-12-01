namespace Aw.Sindri.Ui.Api.Workflows;

/// <summary>The body of POST /sindri/workflow-runs/{run}/rerun (#3204). The app sends no input: the step keeps the input it stored.</summary>
/// <param name="FromNode">The step to run first again.</param>
internal sealed record RerunRunBody(string FromNode);
