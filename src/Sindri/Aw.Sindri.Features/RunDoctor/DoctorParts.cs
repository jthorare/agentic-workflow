using System.Globalization;
using Aw.Sindri.Core.Doctor;

namespace Aw.Sindri.Features.RunDoctor;

/// <summary>Runs doctor parts side by side, each with its own time limit (issue 6585: four reads of the whole map in a row took over a minute).</summary>
internal static class DoctorParts
{
    private const string SlowFix = "sindri doctor (AW_LOG_LEVEL=debug sindri doctor shows each check's time)";

    /// <summary>Runs every part at once and gives their rows in the parts' order.</summary>
    /// <param name="parts">The parts, in the order their rows are listed.</param>
    /// <param name="limit">How long one part may take; a part over it gives one warn row that says so.</param>
    /// <param name="options">Where the rows and the times go.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The rows.</returns>
    internal static async ValueTask<DoctorCheck[]> Run(IReadOnlyList<DoctorPart> parts, TimeSpan limit, DoctorPartsOptions options, CancellationToken cancellationToken)
    {
        var running = parts.Select(part => One(part, limit, options, cancellationToken)).ToArray();
        var rows = new List<DoctorCheck>();
        foreach (var task in running)   // why: awaited in the parts' order, so a row is handed on once every part before it has answered and the order never changes
        {
            var answered = await task.ConfigureAwait(false);
            rows.AddRange(answered);
            foreach (var row in answered)
            {
                options.OnRow?.Invoke(row);
            }
        }

        return [.. rows];
    }

    private static async Task<DoctorCheck[]> One(DoctorPart part, TimeSpan limit, DoctorPartsOptions options, CancellationToken cancellationToken)
    {
        var start = options.Clock.GetTimestamp();
        var rows = await Read(part, limit, options, cancellationToken).ConfigureAwait(false);
        var elapsedMs = (long)options.Clock.GetElapsedTime(start).TotalMilliseconds;
        options.Timer?.Took(part.Name, elapsedMs);
        return [.. rows.Select(row => row with { ElapsedMs = elapsedMs })];
    }

    private static async ValueTask<DoctorCheck[]> Read(DoctorPart part, TimeSpan limit, DoctorPartsOptions options, CancellationToken cancellationToken)
    {
        using var named = options.Running?.Begin(part.Name);
        var work = Task.Run(async () => await part.Run(cancellationToken).ConfigureAwait(false), CancellationToken.None);
        try
        {
            return await work.WaitAsync(limit, options.Clock, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return await AtTheLimit(work, new DoctorCheck(part.Name, CheckState.Warn, string.Create(CultureInfo.InvariantCulture, $"not checked: no answer within {limit.TotalSeconds:0.##} s"), SlowFix)).ConfigureAwait(false);
        }
    }

    /// <summary>What a part gives when the wait for it ended at the limit.</summary>
    /// <param name="work">The part's read.</param>
    /// <param name="notChecked">The row that says it gave no answer.</param>
    /// <returns>The rows.</returns>
    internal static async ValueTask<DoctorCheck[]> AtTheLimit(Task<DoctorCheck[]> work, DoctorCheck notChecked)
    {
        // why: it can be done all the same; its answer is used, and its own error, a timeout of its own included, is the caller's to see
        if (work.IsCompleted)
        {
            return await work.ConfigureAwait(false);
        }

        // why: the read can't be stopped from here; it ends with the command, and its late failure must not surface as an unobserved one
        _ = work.ContinueWith(static late => late.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        return [notChecked];
    }
}
