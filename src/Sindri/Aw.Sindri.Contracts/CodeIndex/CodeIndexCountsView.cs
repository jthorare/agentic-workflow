namespace Aw.Sindri.Contracts.CodeIndex;

/// <summary>What an index holds.</summary>
/// <param name="Files">Files.</param>
/// <param name="Symbols">Symbols.</param>
/// <param name="Edges">Edges.</param>
public sealed record CodeIndexCountsView(int Files, int Symbols, int Edges);
