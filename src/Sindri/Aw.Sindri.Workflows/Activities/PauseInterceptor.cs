using System.Globalization;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Infrastructure.Workflows.Scheduling;
using Temporalio.Activities;
using Temporalio.Exceptions;
using Temporalio.Worker.Interceptors;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>
/// Lets a run live through a pause of the writes (issue 7057). The ledger refuses every write then, and ten refused attempts (about 51 s) fail the run. So what a run records waits here until
/// the writes are open, inside its attempt, and runs again when a pause began under it: those writes are idempotent. A step waits only before it starts: it may have effects outside, so it never runs twice.
/// Every other activity, such as watching an agent, goes on. A stop of the worker ends the wait at once: the record or the step is asked for again after the next start (issue 7119).
/// </summary>
/// <param name="held">The lease this process holds.</param>
internal sealed class PauseInterceptor(HeldLease held) : IWorkerInterceptor
{
    /// <summary>The share of an attempt's time that may go to waiting: half an hour of the hour an attempt has, so a step keeps the other half.</summary>
    internal const double Share = 0.5;

    private const string Step = "GraphRunBlock";

    /// <inheritdoc/>
    public ActivityInboundInterceptor InterceptActivity(ActivityInboundInterceptor nextInterceptor) => new Inbound(nextInterceptor, held);

    /// <inheritdoc/>
    public WorkflowInboundInterceptor InterceptWorkflow(WorkflowInboundInterceptor nextInterceptor) => new AskAgainInterceptor(nextInterceptor);

    /// <summary>Whether an activity waits in a pause: a run's records and its steps.</summary>
    /// <param name="type">The activity type.</param>
    /// <returns>True when it waits.</returns>
    internal static bool Waits(string type) => Records(type) || string.Equals(type, Step, StringComparison.Ordinal);

    // The graph's own activities are its records, all but the step.
    private static bool Records(string type) =>
        (type.StartsWith("Graph", StringComparison.Ordinal) && !string.Equals(type, Step, StringComparison.Ordinal)) || string.Equals(type, "CloseAgentNode", StringComparison.Ordinal);

    private sealed class Inbound(ActivityInboundInterceptor next, HeldLease held) : ActivityInboundInterceptor(next)
    {
        public override async Task<object?> ExecuteActivityAsync(ExecuteActivityInput input)
        {
            var activity = ActivityExecutionContext.Current;
            if (!Waits(activity.Info.ActivityType))
            {
                return await base.ExecuteActivityAsync(input).ConfigureAwait(false);
            }

            var records = Records(activity.Info.ActivityType);
            while (true)
            {
                await Open(activity).ConfigureAwait(false);
                try
                {
                    return await base.ExecuteActivityAsync(input).ConfigureAwait(false);
                }
                catch (Exception) when (records && StoppedBeforeStart.Met(activity))
                {
                    throw StoppedBeforeStart.Failure();   // why: a record may be written twice, so one that the stop cut is asked for again
                }
                catch (Exception e) when (records && held.IsPaused && e is not OperationCanceledException)
                {
                    // why: the pause began under this record, so it was refused; the next round waits
                }
            }
        }

        private async Task Open(ActivityExecutionContext activity)
        {
            if (!held.IsPaused)
            {
                return;
            }

            var longest = (activity.Info.StartToCloseTimeout ?? TimeSpan.FromHours(1)) * Share;
#pragma warning disable RS0030 // why: activity code, not workflow code
            // why: a stop never cancels a local activity, and the worker waits for it to end
            using var bound = CancellationTokenSource.CreateLinkedTokenSource(activity.CancellationToken, activity.WorkerShutdownToken);
            bound.CancelAfter(longest);
#pragma warning restore RS0030
            try
            {
                // a local activity has no heartbeat: its worker is the one that waits for it
                await (activity.Info.IsLocal ? held.WhenResumed(bound.Token) : ActivityHeartbeat.Run(Resumed, bound.Token)).ConfigureAwait(false);
                return;
            }
            catch (OperationCanceledException) when (StoppedBeforeStart.Met(activity))
            {
                throw StoppedBeforeStart.Failure();
            }
            catch (OperationCanceledException) when (!activity.CancellationToken.IsCancellationRequested)
            {
                // the wait ran out; the text below is what a person reads, so it doesn't carry the cancel as its cause
            }

            throw new ApplicationFailureException(string.Create(CultureInfo.InvariantCulture,
                $"{SindriErrors.LeasePaused.Code}: this computer was so busy that Sindri could save nothing for {longest.TotalMinutes:0} minutes, so this step did not run (fix: run it again)"));
        }

        private async Task<bool> Resumed(CancellationToken cancellationToken)
        {
            await held.WhenResumed(cancellationToken).ConfigureAwait(false);
            return true;
        }
    }
}
