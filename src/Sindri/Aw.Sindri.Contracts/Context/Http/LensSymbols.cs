namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>The symbol column of the code band and of the file map: file-level only until the code index answers (Phase 9, S-9a).</summary>
/// <param name="State">'unavailable' when the index cannot answer, 'stale' when it answers from another commit than the map's or the head, else 'ok'.</param>
/// <param name="Reason">'index not built', 'index building', 'index damaged', 'stale', or null.</param>
/// <param name="Items">The symbols (none yet in the lenses' code band).</param>
public sealed record LensSymbols(SymbolsState State, string? Reason, IReadOnlyList<string> Items)
{
    public IReadOnlyList<FileSymbolsRow>? Files { get; init; }
    public IReadOnlyList<SymbolImplements>? Implements { get; init; }
    public string? Commit { get; init; }
    public string? AsOfCommit { get; init; }
    public bool AsOfMismatch { get; init; }
    public string? Code { get; init; }
    public IReadOnlyList<string>? Repos { get; init; }

    /// <inheritdoc />
    public override string ToString() => "LensSymbols(hidden)";
}
