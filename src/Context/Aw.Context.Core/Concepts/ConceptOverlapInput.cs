namespace Aw.Context.Core.Concepts;

/// <summary>One concept as the overlap rule sees it.</summary>
/// <param name="Key">The concept's key ('concept:tab-grouping').</param>
/// <param name="Terms">Its terms.</param>
/// <param name="CodeFiles">The code files of its features.</param>
/// <param name="Pinned">True for a concept the owner pinned; a pin never folds and never takes a twin.</param>
public sealed record ConceptOverlapInput(string Key, IReadOnlyList<string> Terms, IReadOnlyList<string> CodeFiles, bool Pinned);
