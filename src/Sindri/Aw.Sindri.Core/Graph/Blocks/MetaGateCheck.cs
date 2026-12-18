namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>One line of aw-meta's answer: a merge check, or a gate step.</summary>
/// <param name="Name">The check's or the step's name.</param>
/// <param name="Ok">Whether it held or passed.</param>
/// <param name="Detail">aw-meta's detail for a check; the log file's path for a gate step.</param>
public sealed record MetaGateCheck(string Name, bool Ok, string Detail);
