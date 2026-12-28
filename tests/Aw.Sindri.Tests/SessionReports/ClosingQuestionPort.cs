using Aw.Kernel;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Tests.SessionReports;

/// <summary>Counts what a watch posts and closes.</summary>
internal sealed class ClosingQuestionPort : IQuestionPort
{
    private int _posted;
    private int _closed;

    public int Posted => Volatile.Read(ref _posted);

    public int Closed => Volatile.Read(ref _closed);

    public ValueTask<Result<Unit>> Post(QuestionAsk ask, CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _posted);
        return new(Unit.Value);
    }

    public ValueTask<Result<Unit>> Close(WorkflowRunId run, NodeId node, int? item, LaunchId launch, CancellationToken cancellationToken)
    {
        _ = Interlocked.Increment(ref _closed);
        return new(Unit.Value);
    }
}
