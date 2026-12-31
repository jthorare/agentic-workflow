namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>Callers or callees of the code lens: a recorded state when the code index cannot answer, else the edges (S-9a).</summary>
/// <param name="State">'unavailable' when the index cannot answer, 'stale' when it answers from another commit than the map's or the head, else 'ok'.</param>
/// <param name="Reason">'index-not-built', 'index-damaged', 'index-building', 'stale', 'checkout-not-on-main', or a note on an answer that is ok ('graph-unavailable'); null when there is nothing to say.</param>
/// <param name="Items">The edges (at most 100).</param>
public sealed record CodeSymbols(SymbolsState State, string? Reason, IReadOnlyList<CallEdgeRow> Items)
{
    public string? Commit { get; init; }
    public string? AsOfCommit { get; init; }
    public bool AsOfMismatch { get; init; }
    public int Unresolved { get; init; }
    public string? Code { get; init; }

    /// <inheritdoc />
    public override string ToString() => "CodeSymbols(hidden)";
}
