namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The Workflows list's row words (<see cref="Labels"/>, continued): a row's accessible name, and what a cell says when it has no run, no next run or no history (#5227).</summary>
internal static partial class Labels
{
    /// <summary>A workflow row's accessible name.</summary>
    /// <param name="name">The workflow's name.</param>
    /// <param name="word">The state's word in lower case.</param>
    /// <param name="revision">The revision words in lower case.</param>
    /// <param name="changed">Who changed it, in lower case.</param>
    /// <param name="more">What the row's other cells say (last run, next run, run history), in lower case; empty ones are left out.</param>
    /// <returns>The words.</returns>
    internal static string WfRowName(string name, string word, string revision, string changed, params ReadOnlySpan<string> more)
    {
        List<string> parts = [name, word, revision, changed, .. more];
        return string.Join(", ", parts.Where(static p => p.Length > 0));
    }

    /// <summary>The Last run cell of a workflow that has no run.</summary>
    internal const string WfNeverRan = "Never ran";

    /// <summary>The strip cell when Sindri sent no run history for the row.</summary>
    internal const string WfHistoryUnavailable = "History unavailable";

    /// <summary>The tooltip of <see cref="WfHistoryUnavailable"/>.</summary>
    internal const string WfHistoryUnavailableTip = "Sindri sent no run history for this workflow.";

    /// <summary>The Next run cell of a workflow whose trigger is not a schedule.</summary>
    internal const string WfNoSchedule = "No schedule";

    /// <summary>The Next run cell of a paused schedule.</summary>
    internal const string WfNoneWhilePaused = "None while paused";

    /// <summary>The Next run cell of a schedule that is off.</summary>
    internal const string WfNoneWhileOff = "None while off";

    /// <summary>The Next run cell of an active schedule with no next tick.</summary>
    internal const string WfNoneScheduled = "None scheduled";
}
