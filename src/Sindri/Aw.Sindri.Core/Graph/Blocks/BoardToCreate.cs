using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>What a 'board_create' node asks <see cref="IBoardWritePort"/> to create.</summary>
/// <param name="Run">The workflow run creating the board.</param>
/// <param name="Name">The board name, 1 to 120 characters on one line.</param>
/// <param name="Repo">Optional profile repo name or 'owner/name' to filter the board's open PRs.</param>
public sealed record BoardToCreate(WorkflowRunId Run, string Name, string? Repo = null);
