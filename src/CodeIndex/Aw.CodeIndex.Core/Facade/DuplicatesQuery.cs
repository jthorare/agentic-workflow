namespace Aw.CodeIndex.Core.Facade;

/// <summary>Which branch the duplicate check reads (issue 4928).</summary>
/// <param name="Path">The checkout or worktree the branch is in; its main checkout must be a repo of the scope, else the answer is not-indexed.</param>
/// <param name="Base">The base ref; null for the first default branch ref that exists.</param>
/// <param name="Head">The head ref; null for HEAD.</param>
public sealed record DuplicatesQuery(string Path, string? Base = null, string? Head = null);
