using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>Wire types for Worktrees.</summary>
[JsonSerializable(typeof(Worktrees.RemovedWorktree))]
[JsonSerializable(typeof(Worktrees.SweepWorktreesBody))]
[JsonSerializable(typeof(Worktrees.SweepWorktreesResult))]
[JsonSerializable(typeof(Worktrees.WorktreeList))]
public sealed partial class WorktreesJsonContext : JsonSerializerContext;
