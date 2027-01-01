using System.Diagnostics;
using Temporalio.Activities;

#pragma warning disable RS0030 // why: this fixture plants the calls ARCH-WF-001 must find in a helper, and the same kind of call in an activity it must leave alone; it is read as IL and never run

namespace Aw.Architecture.Tests.WorkflowFixtures;

/// <summary>A helper with workflow code and activity code on one type: only what the workflow reaches is reported (an ARCH-WF-001 fixture).</summary>
internal sealed class TransitiveHelper
{
    private readonly Stopwatch _running = Stopwatch.StartNew();   // the activity side constructs the helper, never the workflow

    internal static async Task StepAsync(CancellationToken token) => await SleepAsync(token).ConfigureAwait(true);

    internal static Func<Task> Later(CancellationToken token) => () => Task.Run(static () => { }, token);

    internal static Guid Argument()
    {
        _ = File.Exists("fixture");
        _ = Environment.GetEnvironmentVariable("FIXTURE");
        using var process = Process.Start("fixture");
        return Guid.NewGuid();
    }

    internal static DateTime Uncalled() => DateTime.UtcNow;

    [Activity]
    public async Task<TimeSpan> RecordAsync(Guid id)
    {
        await Task.Delay(id.ToByteArray().Length, ActivityExecutionContext.Current.CancellationToken).ConfigureAwait(false);
        return _running.Elapsed;
    }

    private static async Task SleepAsync(CancellationToken token) => await Task.Delay(1, token).ConfigureAwait(true);
}
