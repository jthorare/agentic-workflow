using System.Text.Json;

namespace Aw.Sindri.Contracts.Workflows;

/// <summary>One execution of one node of a run.</summary>
/// <param name="Node">The node id.</param>
/// <param name="ItemIndex">The item's position counted from 1, or 0 for a node that runs once and for a collect's own row; a for_each node has one per item.</param>
/// <param name="Status">running, waiting, succeeded, failed, skipped or cancelled (read as a string).</param>
/// <param name="Input">The interpolated config the block got, or null.</param>
/// <param name="Output">What the block produced, or null.</param>
/// <param name="Truncated">True when Sindri cut the output to fit its size limit; a cut input never sets it (#3896).</param>
/// <param name="Error">Why it failed, or null.</param>
/// <param name="Agent">Null for a node that is not a run_agent waiting on an agent, else "waiting" or "taken_over".</param>
/// <param name="Raw">The raw text a prompt node got back from the model, cut at 64 KB, or null.</param>
/// <param name="Failure">A failed node run's sentence and fix, or null (absent when the run did not fail or its code has no sentence).</param>
/// <param name="Restored">True when a re-run copied this step from its source run instead of running it again (#4785); absent (false) otherwise.</param>
/// <param name="Seconds">How long the step took, or null while it runs and for a row with no times (skipped, collect, or written before node times) (#3683).</param>
/// <param name="Question">The question the step waits on the owner for, or null (issue 5813).</param>
public sealed record NodeRunView(
    string Node,
    int ItemIndex,
    string Status,
    JsonElement? Input,
    JsonElement? Output,
    bool Truncated,
    string? Error,
    string? Agent = null,
    string? Raw = null,
    double? Seconds = null,
    StepFailureView? Failure = null,
    bool Restored = false,
    StepQuestionView? Question = null)
{
    /// <summary>The step's recovery, or null when there is none or the Sindri is older than the field.</summary>
    public StepRecoveryView? Recovery { get; init; }
}
