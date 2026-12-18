namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>What a 'board_create' node asks <see cref="IBoardWritePort"/> to create.</summary>
/// <param name="Name">The board name, 1 to 80 characters on one line.</param>
/// <param name="Repo">Optional profile repo name or 'owner/name' to filter the board's open PRs.</param>
public sealed record BoardToCreate(string Name, string? Repo = null);
