using Aw.Context.Core.Records;
using Aw.Context.Core.Results;
using Aw.Context.Core.Sources;
using Aw.Kernel;
using Microsoft.Extensions.Logging;

namespace Aw.Context.Features.SyncSources;

/// <summary>
/// Where a tick step's failure is shown. A step runs after its feed's tick and must not fail that tick, so a read or write that fails used to leave only the client's own log line. This writes the first error's code
/// as the source's last outcome in the record store (no backoff: the feed itself worked), where `sindri doctor` and the sync status read it as "last sync failed: CODE", puts the same code on the tick's row, and logs it once.
/// The next tick writes its own outcome first, so a step that works again clears the code.
/// </summary>
/// <param name="clock">The clock the outcome is stamped with, and the steps' own clock.</param>
/// <param name="feeds">The feeds' locks, which the steps write under.</param>
/// <param name="records">The record store the last outcome goes to; null: the row and the log only.</param>
/// <param name="logger">The log; it gets the step's name and the error's code, never a message that could hold Linear's text.</param>
internal sealed partial class StepFailures(TimeProvider clock, RecordFeedSync feeds, IRecordStore? records = null, ILogger<StepFailures>? logger = null)
{
    /// <summary>The clock the tick steps read.</summary>
    public TimeProvider Clock { get; } = clock;

    /// <summary>The feeds' locks, for a step that must not write what a purge removed.</summary>
    public RecordFeedSync Feeds { get; } = feeds;

    /// <summary>Shows one failed step.</summary>
    /// <param name="row">The tick's row.</param>
    /// <param name="source">The feed the step belongs to.</param>
    /// <param name="step">The step's name, for the log.</param>
    /// <param name="error">The first error of the step.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The row with the error's code, unless it already has one (a capped tick keeps its cap code).</returns>
    public async ValueTask<SourceSync> Show(SourceSync row, SourceId source, string step, Error error, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(error);
        if (logger is not null)
        {
            LogFailed(logger, step, source.Value, error.Code);
        }

        if (records is not null)
        {
            // why: a write that fails is dropped, as for a feed's outcome; the next tick writes again
            _ = await records.RecordOutcome(source, new SyncOutcome(Clock.GetUtcNow(), error.Code), cancellationToken).ConfigureAwait(false);
        }

        return row.Code is null ? row with { Code = error.Code } : row;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "tick step {Step} of source {Source} failed: {Code}; the stored rows stay as they were")]
    private static partial void LogFailed(ILogger logger, string step, string source, string code);
}
