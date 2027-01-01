using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Infrastructure.Workflows.Activities;
using Aw.Sindri.Infrastructure.Workflows.Graphs;
using Temporalio.Client;
using Temporalio.Exceptions;

namespace Aw.Sindri.Infrastructure.Workflows.DevServer;

/// <summary>Sends an answer as the 'Answer' update to the <see cref="GraphWorkflow"/> whose workflow id is the run id, or, for a loop item's question, to the batch's <see cref="GraphIterationWorkflow"/> its question recorded; the workflow's validator refuses an answer nothing waits for.</summary>
/// <param name="connect">Gives the Temporal client (a seam so a test passes its own).</param>
internal sealed class TemporalGraphRunAnswerer(Func<CancellationToken, ValueTask<Result<ITemporalClient>>> connect) : IGraphRunAnswerer
{
    /// <summary>An answerer that connects to the dev server 'sindri serve' started, once per answer.</summary>
    /// <param name="frontend">Finds and connects to it.</param>
    public TemporalGraphRunAnswerer(TemporalFrontend frontend)
        : this(ct => (frontend ?? throw new ArgumentNullException(nameof(frontend))).Connect(flag: null, ct))
    {
    }

    /// <summary>How long the update may take; a worker that does not poll would hold it for ever.</summary>
    internal static readonly TimeSpan UpdateLimit = TimeSpan.FromSeconds(10);

    /// <inheritdoc />
    public async ValueTask<Result<Unit>> Answer(GraphAnswer answer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(answer);
        var client = await connect(cancellationToken).ConfigureAwait(false);
        if (client.IsError)
        {
            return SindriErrors.EngineUnavailable.With(client.Error.Message);
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(UpdateLimit);
        try
        {
            var options = new WorkflowUpdateOptions { Id = answer.DeliveryKey, Rpc = new RpcOptions { CancellationToken = limit.Token } };
            _ = await client.Value.GetWorkflowHandle(answer.BatchWorkflow ?? answer.Run.Value).ExecuteUpdateAsync<string>("Answer", [new GraphAnswerInput(answer.Node.Value, answer.Text, answer.Choice, answer.By) { Item = answer.Item ?? 0, Note = answer.Note }], options).ConfigureAwait(false);
            return Unit.Value;
        }
        catch (Exception e) when (e is TemporalException or OperationCanceledException)   // boundary: Temporal said no, the server is down, or the worker did not answer in time
        {
            return AnswerFailure.Of(e, answer.Run.Value);
        }
    }

    /// <summary>How long the question "which answer did you take" may take.</summary>
    internal static readonly TimeSpan TakenLimit = TimeSpan.FromSeconds(5);

    /// <inheritdoc />
    public async ValueTask<Result<GraphAnswer?>> Taken(GraphAnswer answer, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(answer);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TakenLimit);
        try
        {
            var client = await connect(limit.Token).ConfigureAwait(false);
            if (client.IsError)
            {
                return SindriErrors.EngineUnavailable.With(client.Error.Message);
            }

            var options = new WorkflowQueryOptions { Rpc = new RpcOptions { CancellationToken = limit.Token } };
            var taken = await client.Value.GetWorkflowHandle(answer.BatchWorkflow ?? answer.Run.Value).QueryAsync<GraphAnswerInput?>("taken-answer", [answer.Node.Value, answer.Item ?? 0], options).ConfigureAwait(false);
            return taken is null ? null : new GraphAnswer(answer.Run, answer.Node, taken.Text, taken.Choice, taken.By) { Item = answer.Item, BatchWorkflow = answer.BatchWorkflow, Note = taken.Note };
        }
        catch (Exception e) when (e is TemporalException or OperationCanceledException)   // boundary: the server is down, the run is not there, or no worker answered the query in time
        {
            return SindriErrors.EngineUnavailable.With(e.Message);
        }
    }
}
