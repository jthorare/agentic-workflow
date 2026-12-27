using Aw.Kernel;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>The real call port, where a test can answer the first waits itself: a pass of a long wait is 10 minutes of the computer's clock.</summary>
public sealed class RigCalls(IGraphCallPort real) : IGraphCallPort
{
    private int _waits;

    /// <summary>Answers a wait, by its number counted from 1; null lets the real port wait.</summary>
    public Func<int, CancellationToken, Task<GraphCallEnd?>>? Waiting { get; set; }

    /// <summary>How many waits were asked for.</summary>
    public int Waits => Volatile.Read(ref _waits);

    public ValueTask<int> MaxDepth(CancellationToken cancellationToken) => real.MaxDepth(cancellationToken);

    /// <summary>Runs after the real port started the called run and before the block has its id.</summary>
    public Func<CancellationToken, Task>? Started { get; set; }

    public async ValueTask<Result<GraphCalled>> Start(GraphCall call, CancellationToken cancellationToken)
    {
        var called = await real.Start(call, cancellationToken);
        if (Started is { } started)
        {
            await started(cancellationToken);
        }

        return called;
    }

    public async ValueTask<Result<GraphCallEnd>> Wait(WorkflowRunId run, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var number = Interlocked.Increment(ref _waits);
        var answered = Waiting is { } waiting ? await waiting(number, cancellationToken) : null;
        return answered is { } end ? end : await real.Wait(run, timeout, cancellationToken);
    }
}
