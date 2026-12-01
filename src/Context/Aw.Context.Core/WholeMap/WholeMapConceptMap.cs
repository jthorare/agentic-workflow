namespace Aw.Context.Core.WholeMap;

/// <summary>An opened concept's Map tab (#4830): the answer holds a ranked cut of the concept's nodes, and this says how big the cut is and how big the whole was.</summary>
/// <param name="Cap">The most nodes the cut keeps (<see cref="WholeMapRules.ConceptMapCap"/>), so the app never hardcodes it.</param>
/// <param name="Nodes">How many nodes the whole concept holds before the cut (the concept's own node left out).</param>
/// <param name="Edges">How many edges the whole concept holds among those nodes before the cut.</param>
public sealed record WholeMapConceptMap(int Cap, int Nodes, int Edges);
