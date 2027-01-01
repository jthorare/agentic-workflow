using Temporalio.Activities;
using Temporalio.Exceptions;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

/// <summary>
/// A step that had not started when Sindri stopped, or a record that had not ended (issue 7119). A step did nothing yet and a record may be written twice, so it is safe to ask for it again:
/// a record by its retry, and a step, or a record whose last attempt it was, by <see cref="Again{T}"/>.
/// Without this the SDK's core answers for the activity ("Worker is shutting down and this activity did not complete in time"), and that counts as its failure.
/// </summary>
internal static class StoppedBeforeStart
{
    private const string Type = "SindriStoppedBeforeStart";

    // why: over the local retry threshold (1 s), so a record's retry becomes a timer of the run and not another try inside the worker that stops
    private static readonly TimeSpan _retry = TimeSpan.FromSeconds(2);

    /// <summary>What the activity ends with.</summary>
    /// <returns>The failure.</returns>
    internal static ApplicationFailureException Failure() => new("Sindri stopped before this could start; it starts after the next start of Sindri", Type, nextRetryDelay: _retry);

    /// <summary>Whether the worker of an activity stops.</summary>
    /// <param name="activity">The activity.</param>
    /// <returns>True for a stop, false for a cancel of the run.</returns>
    // why: the core starts its stop before the SDK sets the shutdown token, so the cancel can come first; only its reason tells of the stop then
    internal static bool Met(ActivityExecutionContext activity) =>
        activity.WorkerShutdownToken.IsCancellationRequested || (activity.CancellationToken.IsCancellationRequested && activity.CancelReason == ActivityCancelReason.WorkerShutdown);

    /// <summary>Does what comes before a step's block starts; a stop up to its end means that the step did not start.</summary>
    /// <typeparam name="T">What the block needs.</typeparam>
    /// <param name="activity">The step's activity.</param>
    /// <param name="prepare">Reads what the block needs and has no effect outside.</param>
    /// <returns>What <paramref name="prepare"/> gave.</returns>
    internal static async Task<T> Before<T>(ActivityExecutionContext activity, Func<Task<T>> prepare)
    {
        T ready;
        try
        {
            ready = await prepare().ConfigureAwait(false);
        }
        catch (Exception) when (Met(activity))
        {
            throw Failure();
        }

        return Met(activity) ? throw Failure() : ready;
    }

    /// <summary>Schedules an activity, and again when a stop met it before it started and it has no attempt left.</summary>
    /// <typeparam name="T">What the activity gives.</typeparam>
    /// <param name="schedule">Schedules the activity.</param>
    /// <returns>The activity's answer.</returns>
    // why: no patch: no earlier build ended an activity with this type, so no old history gets to the second round
    internal static async Task<T> Again<T>(Func<Task<T>> schedule)
    {
        while (true)
        {
            try
            {
                return await schedule().ConfigureAwait(true);
            }
            catch (FailureException e) when (Is(e))
            {
                // the next round schedules it for the worker of the next start
            }
        }
    }

    // why: the run gets the failure of a local activity as it was thrown, and that of an ordinary one inside an ActivityFailureException
    private static bool Is(FailureException e) =>
        (e as ApplicationFailureException ?? e.InnerException as ApplicationFailureException) is { } failure && string.Equals(failure.ErrorType, Type, StringComparison.Ordinal);
}
