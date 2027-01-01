namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>What 'RecoverAgentNode' returns (PR 7): the report the output folder proves, or why it proves none.</summary>
/// <param name="Outputs">The checked values of the declared outputs as a JSON object; null when the folder does not prove the node finished.</param>
/// <param name="Reason">Why not, in the words a person reads; null when <paramref name="Outputs"/> is set or the folder held nothing.</param>
/// <param name="Files">The declared output files the folder held, as a JSON object by output name (a file that parses is its JSON value, else its text); null when the folder proved the node finished or held none.</param>
/// <param name="Denials">What the sandbox refused in the launch, as one line (DenialSummary.Line); null when the node finished or nothing was refused (#3565).</param>
internal sealed record AgentNodeRecovered(string? Outputs, string? Reason, string? Files = null, string? Denials = null);
