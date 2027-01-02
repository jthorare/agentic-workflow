using System.Text.Json.Serialization;

namespace Aw.Sindri.Infrastructure.Worktrees;

/// <summary>The source-generated context for the worktree registry file.</summary>
[JsonSerializable(typeof(WorktreeRegistryFile))]
internal sealed partial class WorktreeRegistryJsonContext : JsonSerializerContext;
