namespace Aw.Sindri.Contracts.Workflows;

/// <summary>POST /sindri/workflow-runs/{run}/rerun: what a re-run became (#3204).</summary>
/// <param name="Run">The new run's id.</param>
/// <param name="Status">"started", "queued" or "skipped" (then nothing was stored).</param>
/// <param name="Source">The run it was started from.</param>
/// <param name="Restored">The steps whose stored output the new run took from the source.</param>
/// <param name="Rerun">The steps the new run runs again: the chosen step and every step after it.</param>
public sealed record WorkflowRerunStarted(string Run, string Status, string Source, IReadOnlyList<string> Restored, IReadOnlyList<string> Rerun);
