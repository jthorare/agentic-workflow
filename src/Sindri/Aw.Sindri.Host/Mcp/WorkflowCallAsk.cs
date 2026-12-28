using Aw.Sindri.Features.GetWorkflowRun;

namespace Aw.Sindri.Host.Mcp;

/// <summary>What a run asks.</summary>
/// <param name="Questions">The questions.</param>
/// <param name="AnsweredBy">Who answers them.</param>
internal sealed record WorkflowCallAsk(IReadOnlyList<WaitedQuestion> Questions, string AnsweredBy);
