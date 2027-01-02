using System.Text.Json.Serialization;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.SweepWorktrees;

/// <summary>What a sweep found.</summary>
/// <param name="Applied">True when it removed them.</param>
/// <param name="Reclaimed">The clean, merged worktrees and the finished ones under '.claude/worktrees', which have no id (removed when applied).</param>
/// <param name="Skipped">The worktrees it kept, with why: ignored files worth keeping or, for an apply, changes (SND-WT-004) or a failure.</param>
internal sealed record SweepWorktreesResponse(bool Applied, IReadOnlyList<WorktreeView> Reclaimed, IReadOnlyList<SweepSkip> Skipped)
{
    /// <summary>The finished worktrees under '.claude/worktrees' that stay and whose .NET build output went, or would go (issue 7651).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? Cleared { get; init; }
}
