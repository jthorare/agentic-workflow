using Aw.Sindri.Core.Forge;

namespace Aw.Sindri.Features.Boards;

/// <summary>What one pass of the sweep read about a repo.</summary>
/// <param name="Repo">'owner/name' as the forge names it.</param>
/// <param name="Usual">The default branch; null when the repo has no open pull request.</param>
/// <param name="Heads">The open pull requests.</param>
internal sealed record RepoHeads(string Repo, string? Usual, IReadOnlyList<OpenHead> Heads);
