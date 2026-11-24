using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Ports;

namespace Aw.Meta.Features.ProblemSync;

/// <summary>
/// Turns one session's retry guard state file into problem events, on edges only: it compares the open problem keys of the file
/// with the set kept in the key-value store for that session and appends problem.opened, problem.changed, problem.escalated,
/// problem.resolved and problem.overridden for the differences. A second run on the same file appends nothing.
/// </summary>
/// <param name="files">The retry guard's state files.</param>
/// <param name="values">Holds each session's last open set.</param>
/// <param name="events">Appends the events.</param>
/// <param name="clock">Dates the events.</param>
internal sealed class SyncProblemsService(IRetryGuardFiles files, IKeyValueStore values, MetaEventSink events, TimeProvider clock) : IService<SyncProblemsRequest, SyncProblemsResponse>
{
    public ValueTask<Result<SyncProblemsResponse>> Handle(SyncProblemsRequest request, CancellationToken cancellationToken)
    {
        _ = (files, values, events, clock);   // the red commit's stub: the implementation reads them
        throw new NotSupportedException();
    }
}
