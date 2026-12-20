using Aw.Kernel;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.InboxTriage;

/// <summary>
/// The engine's singleton <see cref="ITriageAnswerPort"/>: the graph blocks are singletons and <see cref="TriageAnswerPort"/> is scoped, so the registration lambda opens a scope per call
/// and this port calls through it (ARCH-DI-001: only a registration lambda resolves from the provider).
/// </summary>
/// <param name="inScope">Answers one question through a scoped <see cref="TriageAnswerPort"/>.</param>
internal sealed class ScopedTriageAnswerPort(Func<WorkflowRunId, TriageAnswerAsk, CancellationToken, ValueTask<Result<TriageAnswered>>> inScope) : ITriageAnswerPort
{
    public ValueTask<Result<TriageAnswered>> Answer(WorkflowRunId run, TriageAnswerAsk answer, CancellationToken cancellationToken) => inScope(run, answer, cancellationToken);
}
