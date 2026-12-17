using System.Globalization;

namespace Aw.Sindri.Features.Boards;

/// <summary>What one pass of <see cref="BoardWorktreeWatch"/> recorded.</summary>
/// <param name="Tracked">Registered worktrees that had no row.</param>
/// <param name="Bound">Worktrees bound to a PR.</param>
/// <param name="Released">Rows whose worktree is gone from the registry.</param>
internal sealed record WorktreeChanges(int Tracked, int Bound, int Released)
{
    /// <summary>A pass that recorded nothing.</summary>
    public static WorktreeChanges None { get; } = new(0, 0, 0);

    /// <summary>The run's summary, or null when nothing was recorded.</summary>
    /// <returns>'ok: 2 worktree(s) tracked, 1 bound to a PR, 0 released'.</returns>
    public string? Words() => this == None ? null : string.Create(CultureInfo.InvariantCulture, $"ok: {Tracked} worktree(s) tracked, {Bound} bound to a PR, {Released} released");
}
