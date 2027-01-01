namespace Aw.Context.Core.ConceptSynthesis;

/// <summary>Each record's nearest rows from one grouping, kept so the next one compares only what changed. It holds no vector, only a fingerprint of each.</summary>
/// <param name="Neighbours">The <see cref="GroupingSettings.Neighbours"/> the lists were made with.</param>
/// <param name="Records">The key of each row.</param>
/// <param name="Prints">The fingerprint of each row's vector.</param>
/// <param name="Lists">Each row's nearest rows, best score first and ties in row order, the row itself among them.</param>
internal sealed record NeighbourLists(int Neighbours, IReadOnlyList<string> Records, IReadOnlyList<UInt128> Prints, IReadOnlyList<IReadOnlyList<Neighbour>> Lists);
