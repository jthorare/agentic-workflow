namespace Aw.Sindri.Contracts.Workflows;

/// <summary>How a run says it ended, beside its status.</summary>
/// <param name="Kind">'done', 'stopped' or 'nothing'; a newer Sindri may say another word.</param>
/// <param name="Text">One sentence a workflow or an agent wrote.</param>
/// <param name="By">'person', 'session' or 'workflow'.</param>
public sealed record RunOutcomeView(string Kind, string Text, string By);
