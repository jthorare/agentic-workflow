namespace Aw.Sindri.Core.Boards;

/// <summary>Candidate binding fields checked by <see cref="BoardBindingRules.Validate"/> (issue 5248).</summary>
/// <param name="Column">The watched board column.</param>
/// <param name="Event">The event kind ('enter', 'exit' or 'action').</param>
/// <param name="ActionName">Action name when Event is 'action', or null.</param>
/// <param name="OutcomeDestination">Optional column moved to on success.</param>
/// <param name="SpecHash">Pinned workflow spec hash ('sha256:...').</param>
public sealed record BoardBindingDraft(string? Column, string? Event, string? ActionName, string? OutcomeDestination, string? SpecHash)
{
    /// <summary>The rule is a column's own rule, which holds its skills.</summary>
    public bool HasSkills { get; init; }

    /// <summary>A column's own rule also pins a workflow, so its spec hash is checked too.</summary>
    public bool HasWorkflow { get; init; }

    /// <summary>How many times a card may enter the column on its own (1 to 5); null is once.</summary>
    public int? MaxAutoEntries { get; init; }
}
