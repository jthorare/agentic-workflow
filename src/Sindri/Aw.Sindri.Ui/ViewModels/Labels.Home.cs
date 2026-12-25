namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): Home's empty lines when the API served no sentence (F3 home spec §3).</summary>
internal static partial class Labels
{
    /// <summary>Needs you, nothing waiting.</summary>
    internal const string HomeNothingNeedsYou = "Nothing needs you.";

    /// <summary>A stalled Running card's body, in place of the banner's sentence.</summary>
    internal const string QueueNothingRunning = "Nothing running.";

    /// <summary>A stalled Queued card's body, in place of the banner's sentence.</summary>
    internal const string QueueNothingQueued = "Nothing queued.";

    /// <summary>"Workflow run morning-check@1:1".</summary>
    /// <param name="run">The run's id.</param>
    /// <returns>The line under a running run.</returns>
    internal static string HomeRunMeta(string run) => "Workflow run " + run;

    /// <summary>"Nothing running. Start a workflow to see it here."</summary>
    internal const string HomeNothingRunning = "Nothing running. Start a workflow to see it here.";

    /// <summary>Home's Running card when its first read failed.</summary>
    internal const string RunningReadFailed = "Couldn't load what's running";

    /// <summary>Home's Queued card when its first read failed.</summary>
    internal const string QueuedReadFailed = "Couldn't load the queue";

    /// <summary>Accessible name for Retry beside Home's stalled Needs you banner.</summary>
    internal const string RetryNeedsYou = "Retry needs you";

    /// <summary>Accessible name for Retry on Home's Running card.</summary>
    internal const string RetryRunning = "Retry running";

    /// <summary>Accessible name for Retry on Home's Queued card.</summary>
    internal const string RetryQueued = "Retry queued";

    /// <summary>Accessible name for Retry beside Home's stale health strip.</summary>
    internal const string RetryHealth = "Retry health";
}
