using System.Text.Json.Nodes;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>The body of POST /sindri/workflow-runs/{run}/rerun.</summary>
/// <param name="FromNode">The step to run first again.</param>
/// <param name="Continue">Finish an interrupted, lost or idle step on its saved worktree and branch.</param>
/// <param name="Input">A JSON object that replaces the step's stored input, or null. The service refuses a value that is not an object (SND-GRAPH-106).</param>
public sealed record RerunWorkflowRunBody(string FromNode, JsonNode? Input = null, bool Continue = false);
