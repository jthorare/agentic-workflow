using System.Diagnostics;
using System.Globalization;
using Aw.Sindri.Core.Doctor;

namespace Aw.Sindri.Features.RunDoctor;

/// <summary>One part of a doctor pass that needs no other part: the name its row takes when it gives no answer, and the read that gives its rows.</summary>
/// <param name="Name">The row's name when the part hits its time limit.</param>
/// <param name="Run">Reads the part's rows.</param>
internal sealed record DoctorPart(string Name, Func<CancellationToken, ValueTask<DoctorCheck[]>> Run);

/// <summary>Where a pass hands its rows and times on.</summary>
/// <param name="OnRow">Takes each row as soon as it and every row before it are known; null takes none.</param>
/// <param name="Timer">Takes each part's time; null takes none.</param>
internal sealed record DoctorPartsOptions(Action<DoctorCheck>? OnRow = null, IPartTimer? Timer = null);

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
        var running = parts.Select(part => One(part, limit, options.Timer, cancellationToken)).ToArray();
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

    private static async Task<DoctorCheck[]> One(DoctorPart part, TimeSpan limit, IPartTimer? timer, CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        var work = Task.Run(async () => await part.Run(cancellationToken).ConfigureAwait(false), CancellationToken.None);
        try
        {
            return await work.WaitAsync(limit, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException) when (!work.IsCompleted)   // why: a part that throws its own timeout has answered, and that error is the caller's to see
        {
            // why: the read can't be stopped from here; it ends with the command, and its late failure must not surface as an unobserved one
            _ = work.ContinueWith(static late => late.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
            return [new DoctorCheck(part.Name, CheckState.Warn, string.Create(CultureInfo.InvariantCulture, $"not checked: no answer within {limit.TotalSeconds:0.##} s"), SlowFix)];
        }
        finally
        {
            timer?.Took(part.Name, watch.ElapsedMilliseconds);
        }
    }
}
