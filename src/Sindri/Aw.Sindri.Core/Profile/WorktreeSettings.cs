using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Profile;

/// <summary>
/// The profile's top-level 'worktrees:' block (boards spec PR 2): how Sindri makes the worktrees its launches work in, and where the one worktree root per repo is. Left out of the canonical JSON
/// when absent, so a profile without it keeps its hash. The root is read here and from the host's environment only, never from a file in the repo.
/// </summary>
/// <param name="Strategy">'git_worktree' (the default: 'git worktree add') or 'clove' (a copy-on-write clone through the clove CLI).</param>
/// <param name="Root">The folder that holds one worktree root per repo, absolute or starting with '~/'; a repo's root is '&lt;root&gt;/&lt;repo&gt;'. Null: '$AW_WORKTREE_ROOT', else '~/repos/aw-wt/&lt;repo&gt;'.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record WorktreeSettings(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Strategy = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Root = null)
{
    /// <summary>The 'git worktree add' strategy, the default.</summary>
    public const string GitWorktree = "git_worktree";

    /// <summary>The clove strategy: a copy-on-write clone made by the clove CLI.</summary>
    public const string Clove = "clove";

    /// <summary>How long the worktree of a failed or stopped workflow run stays, as a duration ('24h', '2d'); null for <see cref="DefaultKeepAfterRun"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? KeepAfterRun { get; init; }

    /// <summary>The wait when the profile names none.</summary>
    public static TimeSpan DefaultKeepAfterRun { get; } = TimeSpan.FromHours(24);

    /// <summary>Whether the profile picks clove; an absent block or strategy is git.</summary>
    /// <param name="settings">The profile's block, or null.</param>
    /// <returns>True for 'clove'.</returns>
    public static bool UsesClove(WorktreeSettings? settings) => string.Equals(settings?.Strategy, Clove, StringComparison.Ordinal);
}
