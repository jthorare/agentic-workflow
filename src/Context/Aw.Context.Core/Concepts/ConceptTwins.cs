namespace Aw.Context.Core.Concepts;

/// <summary>A concept and the concepts that fold into it.</summary>
/// <param name="Primary">The key of the largest concept of the group.</param>
/// <param name="Twins">The keys of the concepts that overlap it, in the order of the input.</param>
public sealed record ConceptTwins(string Primary, IReadOnlyList<string> Twins);
