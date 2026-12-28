namespace Aw.Sindri.Features.Boards;

/// <summary>A branch a card's work is on.</summary>
/// <param name="Repo">The repo, 'owner/name'.</param>
/// <param name="Branch">The branch.</param>
internal sealed record CardBranch(string Repo, string Branch);
