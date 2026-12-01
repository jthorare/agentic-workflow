namespace Aw.Sindri.Ui.Api.Context;

/// <summary>The cut of an opened concept's Map tab (#4830): how many nodes the answer may hold, and how big the concept was before the cut.</summary>
/// <param name="Cap">The most nodes the cut keeps.</param>
/// <param name="Nodes">How many nodes the whole concept holds before the cut.</param>
/// <param name="Edges">How many edges the whole concept holds among those nodes before the cut.</param>
internal sealed record WholeConceptMap(int Cap, int Nodes, int Edges);
