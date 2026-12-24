namespace Aw.Sindri.Core.Boards;

/// <summary>Pure evaluation outcome of a board column-to-workflow binding against a card transition (issue 5248).</summary>
/// <param name="ShouldDispatch">True when the binding should dispatch its pinned workflow revision.</param>
/// <param name="Code">Error or skip code when not dispatching, or null when dispatching.</param>
/// <param name="Reason">Plain reason when not dispatching, or null when dispatching.</param>
/// <param name="MappedInputs">Rendered workflow payload inputs when dispatching or previewing.</param>
/// <param name="DedupeKey">Deterministic transition + binding-revision idempotency key when dispatching.</param>
public sealed record BoardBindingDecision(
    bool ShouldDispatch,
    string? Code = null,
    string? Reason = null,
    IReadOnlyDictionary<string, string>? MappedInputs = null,
    string? DedupeKey = null);
