using Temporalio.Exceptions;

namespace Aw.Sindri.Infrastructure.Workflows;

/// <summary>
/// A record or a step that still waited for the writes to open when Sindri stopped (issue 7119). It did nothing yet, so it is safe to ask for it again:
/// a record by its retry, a step, which has one attempt, by <see cref="Again{T}"/>.
/// </summary>
internal static class StoppedBeforeStart
{
    private const string Type = "SindriStoppedBeforeStart";

    // why: over the local retry threshold (1 s), so a record's retry becomes a timer of the run and not another try inside the worker that stops
    private static readonly TimeSpan _retry = TimeSpan.FromSeconds(2);

    /// <summary>What the activity ends with.</summary>
    /// <returns>The failure.</returns>
    internal static ApplicationFailureException Failure() => new("Sindri stopped before this could start; it starts after the next start of Sindri", Type, nextRetryDelay: _retry);

    /// <summary>Runs a step, and again when a stop met it before it started.</summary>
    /// <typeparam name="T">What the step gives.</typeparam>
    /// <param name="step">Schedules the step's activity.</param>
    /// <returns>The step's answer.</returns>
    // why: no patch: no earlier build ended an activity with this type, so no old history gets to the second round
    internal static async Task<T> Again<T>(Func<Task<T>> step)
    {
        while (true)
        {
            try
            {
                return await step().ConfigureAwait(true);
            }
            catch (ActivityFailureException e) when (e.InnerException is ApplicationFailureException failure && string.Equals(failure.ErrorType, Type, StringComparison.Ordinal))
            {
                // the next round schedules it for the worker of the next start
            }
        }
    }
}
