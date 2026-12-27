namespace Aw.Sindri.Core.Boards;

/// <summary>One step that ran again.</summary>
/// <param name="Workflow">The workflow's slug.</param>
/// <param name="Step">The node id.</param>
/// <param name="Times">How many times it ran again.</param>
public sealed record BoardRepeatedStep(string Workflow, string Step, int Times);
