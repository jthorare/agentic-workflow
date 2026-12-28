using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Features.RecordServiceRun;

namespace Aw.Sindri.Host.Server;

/// <summary>Writing a run's row, and what a stop does to a write it meets (#5651).</summary>
internal sealed partial class SchedulerHost
{
    /// <summary>How long a stop waits for a row that is being written: well inside the 30 s the host gives all its services, and the limit launchd or systemd adds around that.</summary>
    internal static readonly TimeSpan StopWait = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Appends the run's 'service.ran' (API spec C8); a failure to record is logged and the schedule goes on. The stop doesn't cancel the write: the run is over, and a failure
    /// that isn't in the ledger is forgotten by the next start. But the stop must end, so it waits <see cref="StopWait"/> at most, then logs the lost row and goes on.
    /// </summary>
    private async Task<bool> Record(IServiceProvider services, RecordServiceRunRequest request, CancellationToken stopping)
    {
        // why: SQLite blocks the thread while the ledger is locked; once the stop began the write gets its own, so the wait below can end
        var write = stopping.IsCancellationRequested ? Task.Run(() => Append(services, request), CancellationToken.None) : Append(services, request);
        if (!await Ended(write, stopping).ConfigureAwait(false))
        {
            LogRecordLost(log, request.Service.Value, (int)StopWait.TotalSeconds);
            return false;
        }

        var recorded = await write.ConfigureAwait(false);
        if (recorded.IsError)
        {
            LogRecordFailed(log, request.Service.Value, recorded.Error.Code, recorded.Error.Message);
        }

        return recorded.IsSuccess;
    }

    private static async Task<Result<RecordServiceRunResponse>> Append(IServiceProvider services, RecordServiceRunRequest request)
    {
        try
        {
            return await services.GetRequiredService<IService<RecordServiceRunRequest, RecordServiceRunResponse>>().Handle(request, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception e)   // boundary: recording one run must not stop later slots
        {
            return SindriErrors.LedgerUnavailable.With(e.Message);
        }
    }

    /// <summary>Waits for the write; false when the stop came and the write still isn't done <see cref="StopWait"/> later.</summary>
    private async Task<bool> Ended(Task write, CancellationToken stopping)
    {
        if (write.IsCompleted)
        {
            return true;
        }

        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var registration = stopping.Register(stopped.SetResult);
        await using (registration.ConfigureAwait(false))
        {
            _ = await Task.WhenAny(write, stopped.Task).ConfigureAwait(false);
        }

        _ = write.IsCompleted ? write : await Task.WhenAny(write, Task.Delay(StopWait, clock, CancellationToken.None)).ConfigureAwait(false);
        return write.IsCompleted;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "SND-SCHED-001 service '{Service}' ran but its service.ran wasn't recorded: {Code} {Detail}")]
    private static partial void LogRecordFailed(ILogger logger, string service, string code, string detail);

    [LoggerMessage(Level = LogLevel.Warning, Message = "SND-SCHED-001 service '{Service}' ran but its service.ran is lost: the ledger didn't take it within {Seconds} s of the stop")]
    private static partial void LogRecordLost(ILogger logger, string service, int seconds);
}
