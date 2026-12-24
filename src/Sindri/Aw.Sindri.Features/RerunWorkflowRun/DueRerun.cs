using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Features.RerunWorkflowRun;

/// <summary>A re-run an answer asks for.</summary>
/// <param name="Source">The run that succeeded.</param>
/// <param name="Question">The 'ask_owner' node that was answered.</param>
/// <param name="From">The step the re-run starts from.</param>
/// <param name="Answer">The answer.</param>
/// <param name="Input">The new run's input.</param>
/// <param name="By">Who answered, as the node output says it.</param>
internal sealed record DueRerun(WorkflowRun Source, NodeId Question, string From, string Answer, string Input, string By);
