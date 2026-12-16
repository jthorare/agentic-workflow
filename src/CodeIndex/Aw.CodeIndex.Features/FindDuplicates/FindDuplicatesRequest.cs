using Aw.CodeIndex.Core.Facade;

namespace Aw.CodeIndex.Features.FindDuplicates;

/// <summary>Checks a branch's new symbols against the repo's index for repeated logic and tests (issue 4928).</summary>
/// <param name="Scope">The caller's repos; the checkout must be one of them, else the answer is not-indexed.</param>
/// <param name="Path">The checkout or worktree the branch is in.</param>
/// <param name="Base">The base ref; null for the first default branch ref that exists.</param>
/// <param name="Head">The head ref; null for HEAD.</param>
public sealed record FindDuplicatesRequest(CodeIndexScope Scope, string Path, string? Base = null, string? Head = null);
