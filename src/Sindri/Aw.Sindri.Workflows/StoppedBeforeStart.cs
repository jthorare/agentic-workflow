using Temporalio.Exceptions;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>
/// A record or a step that still waited for the writes to open when Sindri stopped (issue 7119). It did nothing yet, so it is safe to ask for it again:
/// a record by its retry, and a step, or a record whose last attempt it was, by <see cref="Again{T}"/>.
/// </summary>
internal static class StoppedBeforeStart
{
    private const string Type = "SindriStoppedBeforeStart";

    // why: over the local retry threshold (1 s), so a record's retry becomes a timer of the run and not another try inside the worker that stops
    private static readonly TimeSpan _retry = TimeSpan.FromSeconds(2);

    /// <summary>What the activity ends with.</summary>
    /// <returns>The failure.</returns>
    internal static ApplicationFailureException Failure() => new("Sindri stopped before this could start; it starts after the next start of Sindri", Type, nextRetryDelay: _retry);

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
