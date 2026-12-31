namespace Aw.Sindri.Contracts.Context;

/// <summary>The code lens.</summary>
/// <param name="Files">Files, as served.</param>
/// <param name="Symbols">Symbols, as served.</param>
/// <param name="Counts">Counts, as served.</param>
public sealed record CodeBand(
    IReadOnlyList<CodeFile> Files,
    SymbolsView Symbols,
    CodeCounts Counts);
