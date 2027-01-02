namespace Aw.Sindri.Contracts.Reviews;

/// <summary>The JSON a custom review button of kind workflow hands to POST /sindri/workflows/{slug}/runs (#5525 R3): the PR's values, as data (a workflow reads them as fields, never as shell text).</summary>
/// <param name="Url">The PR's address.</param>
/// <param name="Number">The PR number.</param>
/// <param name="Repo">owner/name.</param>
/// <param name="Head">The head branch.</param>
/// <param name="Base">The base branch.</param>
public sealed record ReviewActionWorkflowPayload(string Url, int Number, string Repo, string Head, string Base);
