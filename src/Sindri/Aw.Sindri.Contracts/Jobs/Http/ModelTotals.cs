namespace Aw.Sindri.Contracts.Jobs.Http;

/// <summary>A job's model calls added up (‘JobRow.Models’), folded from its 'context.model.called' events. No cost: nothing reads or computes a price.</summary>
/// <param name="Calls">Calls made.</param>
/// <param name="FailedCalls">Calls no harness answered.</param>
/// <param name="InputTokens">Input tokens over all calls (reported or estimated per call).</param>
/// <param name="OutputTokens">Output tokens over all calls.</param>
/// <param name="AnsweredBy">The distinct harness and model pairs that answered, in the order first seen, with counts.</param>
/// <param name="FellBack">Calls a later harness answered after an earlier one limited, failed or was skipped.</param>
public sealed record ModelTotals(
    int Calls,
    int FailedCalls,
    long InputTokens,
    long OutputTokens,
    IReadOnlyList<ModelAnsweredCount> AnsweredBy,
    int FellBack = 0)
{
    /// <inheritdoc />
    public override string ToString() => "ModelTotals(hidden)";
}
