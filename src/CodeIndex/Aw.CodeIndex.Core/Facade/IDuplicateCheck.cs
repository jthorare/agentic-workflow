using Aw.Kernel;

namespace Aw.CodeIndex.Core.Facade;

/// <summary>
/// The code index's duplicate check (issue 4928), a facade beside <see cref="ICodeIndex"/>: a surface calls it with Core records only.
/// It reads the repo's index and git, never writes, and calls no model.
/// </summary>
public interface IDuplicateCheck
{
    /// <summary>Checks a branch's new and rewritten symbols against the repo's index for repeated logic and tests.</summary>
    /// <param name="scope">The caller's repos.</param>
    /// <param name="query">The checkout and the refs.</param>
    /// <param name="cancellationToken">Cancels the check.</param>
    /// <returns>The answer (not-indexed when the checkout's repo is outside the scope or has no index yet); SND-CODEIDX-002 for a path outside git or an unknown ref, 012 for a refused ref, 010 for a damaged index.</returns>
    public ValueTask<Result<DuplicatesAnswer>> Check(CodeIndexScope scope, DuplicatesQuery query, CancellationToken cancellationToken);
}
