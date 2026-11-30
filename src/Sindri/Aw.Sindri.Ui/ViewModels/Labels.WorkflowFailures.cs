namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the frame around a failed run's sentence (#3304). The sentence and the fix are Sindri's, never built here.</summary>
internal static partial class Labels
{
    /// <summary>The heading over the engine's own text of a failed run.</summary>
    internal const string WfFailureDetails = "Details";

    /// <summary>Under "Open that run", when the called run's workflow no longer exists, or was deleted and the run with it (#4672).</summary>
    internal const string WfCalledWorkflowDeleted = "That run's workflow was deleted.";

    /// <summary>Under "Open that run", when the called run is no longer there to read.</summary>
    internal const string WfCalledRunGone = "That run is no longer kept.";

    /// <summary>On a run opened through "Open that run", when its crumb was pressed and the run the person came from is no longer there to read (#4672).</summary>
    internal const string WfParentRunGone = "The run you came from is no longer kept.";

    /// <summary>A failed run's heading.</summary>
    /// <param name="step">The failed step's title, as served.</param>
    /// <returns>The words.</returns>
    internal static string WfFailedAt(string step) => "Failed at " + step;

    /// <summary>A failed run header's accessible name.</summary>
    /// <param name="heading">"Failed at Check".</param>
    /// <param name="sentence">Sindri's sentence.</param>
    /// <returns>The words.</returns>
    internal static string WfFailureName(string heading, string sentence) => heading + ". " + sentence;
}
