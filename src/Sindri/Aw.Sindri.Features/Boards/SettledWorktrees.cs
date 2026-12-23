namespace Aw.Sindri.Features.Boards;

/// <summary>What 'board_settle' did to a card's worktrees.</summary>
/// <param name="Removed">The trees it removed: a tracked one by its id, one a workflow run made by its folder.</param>
/// <param name="Kept">The trees it left as they are, each a line with the folder and the reason.</param>
internal sealed record SettledWorktrees(IReadOnlyList<string> Removed, IReadOnlyList<string> Kept);
