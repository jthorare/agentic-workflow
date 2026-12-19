using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Features.Boards;

/// <summary>The outcome of a run that a board binding started (issue 5567). Not built yet.</summary>
internal sealed class BoardRunOutcomes(BoardBindings store, IWorkflowRunStore runs, IBoardCards cards, ICardAutomationGate gate, BoardBindingDispatcher dispatcher, BoardRunPass pass) : IBoardRunOutcomes
{
    /// <inheritdoc />
    public ValueTask<Result<bool>> Settle(WorkflowRunId run, CancellationToken cancellationToken) => throw new NotSupportedException($"{store} {runs} {cards} {gate} {dispatcher} {pass}");

    /// <inheritdoc />
    public ValueTask<Result<int>> SettleEnded(CancellationToken cancellationToken) => throw new NotSupportedException();
}
