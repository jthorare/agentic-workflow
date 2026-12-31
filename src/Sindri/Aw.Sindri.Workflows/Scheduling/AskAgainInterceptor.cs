using Aw.Sindri.Infrastructure.Workflows.Activities;
using Temporalio.Worker.Interceptors;

namespace Aw.Sindri.Infrastructure.Workflows.Scheduling;

/// <summary>
/// The run's side of <see cref="PauseInterceptor"/>: a record or a step that a stop of Sindri met before it started is asked for again (<see cref="StoppedBeforeStart.Again{T}"/>).
/// It sits on the worker, so a new record in a workflow has it too. Every other activity passes as it is.
/// </summary>
/// <param name="next">The next interceptor.</param>
[WorkflowSchedulerCode]
internal sealed class AskAgainInterceptor(WorkflowInboundInterceptor next) : WorkflowInboundInterceptor(next)
{
    /// <inheritdoc/>
    public override void Init(WorkflowOutboundInterceptor outbound) => base.Init(new Outbound(outbound));

    private sealed class Outbound(WorkflowOutboundInterceptor next) : WorkflowOutboundInterceptor(next)
    {
        public override Task<TResult> ScheduleActivityAsync<TResult>(ScheduleActivityInput input) =>
            PauseInterceptor.Waits(input.Activity) ? StoppedBeforeStart.Again(() => base.ScheduleActivityAsync<TResult>(input)) : base.ScheduleActivityAsync<TResult>(input);

        public override Task<TResult> ScheduleLocalActivityAsync<TResult>(ScheduleLocalActivityInput input) =>
            PauseInterceptor.Waits(input.Activity) ? StoppedBeforeStart.Again(() => base.ScheduleLocalActivityAsync<TResult>(input)) : base.ScheduleLocalActivityAsync<TResult>(input);
    }
}
