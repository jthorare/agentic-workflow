using System.Collections.Concurrent;
using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>An <see cref="IBoardRunOutcomes"/> that records the runs it was asked to settle and can be told to fail.</summary>
internal sealed class SpyBoardRunOutcomes : IBoardRunOutcomes
{
    private readonly ConcurrentQueue<string> _runs = new();

    /// <summary>When set, <see cref="Settle"/> answers this error.</summary>
    public Error? Fail { get; set; }

    /// <summary>The runs <see cref="Settle"/> got, in order.</summary>
    public IReadOnlyList<string> Runs => [.. _runs];

    public ValueTask<Result<bool>> Settle(WorkflowRunId run, CancellationToken cancellationToken)
    {
        _runs.Enqueue(run.Value);
        return ValueTask.FromResult<Result<bool>>(Fail is { } failed ? failed : false);
    }

    public ValueTask<Result<int>> SettleEnded(CancellationToken cancellationToken) => throw new NotSupportedException();
}
