using Aw.Kernel;

namespace Aw.Sindri.Core;

public static partial class SindriErrors
{
    /// <summary>
    /// SND-WT-001: a worktree request is not valid: the base is not a full 40-hex sha, the repo or path is not absolute, the branch is not usable, or the path is inside another worktree. The
    /// host commit refuses with it too: a bad message (empty, too long, control characters, a 'Signed-off-by' or 'Sindri-*' trailer), a bad path (absolute, '..', a leading '-' or ':', inside
    /// .git, or through a symlink), a worktree reached through a symlink or not git's top level, or a file with a 'filter' attribute that names a driver (Git LFS, git-crypt, or 'filter=', the empty name).
    /// </summary>
    public static readonly ErrorDefinition WorktreeInvalid = new("SND-WT-001", ErrorKind.Invalid, "The worktree request is not valid");

    /// <summary>SND-WT-002: the worktree path (or its branch) already exists at a different base or branch; nothing is reset, so the engine parks.</summary>
    public static readonly ErrorDefinition WorktreeConflict = new("SND-WT-002", ErrorKind.Conflict, "The worktree path or branch is already in use at a different base");

    /// <summary>SND-WT-003: git failed: the command failed, the repo is missing, or the commit is unknown.</summary>
    public static readonly ErrorDefinition WorktreeGitFailed = new("SND-WT-003", ErrorKind.Unavailable, "git could not create or remove the worktree");

    /// <summary>SND-WT-004: the worktree has uncommitted or untracked files, or commits that are not pushed, or changes in files marked assume-unchanged or skip-worktree, or it is a folder without '.git' that a cut-off remove left (nothing can check it); it is left as it is, never discarded.</summary>
    public static readonly ErrorDefinition WorktreeDirty = new("SND-WT-004", ErrorKind.Conflict, "The worktree has uncommitted changes");

    /// <summary>SND-WT-005: a session already holds 3 tracked worktrees, or the repo holds 64; remove one first. A record whose folder is gone does not count.</summary>
    public static readonly ErrorDefinition WorktreeQuota = new("SND-WT-005", ErrorKind.Conflict, "The worktree quota is used up");

    /// <summary>SND-WT-006: no tracked worktree has that id (a path is never an id).</summary>
    public static readonly ErrorDefinition WorktreeUnknown = new("SND-WT-006", ErrorKind.NotFound, "No tracked worktree has that id");

    /// <summary>SND-WT-007: a process or another remove still works in the worktree, or a rebase, merge, cherry-pick, revert or bisect is under way in it, or it was made again since the remove looked at it, so it is not removed.</summary>
    public static readonly ErrorDefinition WorktreeInUse = new("SND-WT-007", ErrorKind.Conflict, "The worktree is in use: a process, another remove or a new create works in it");

    /// <summary>SND-WT-008: the base a worktree create names ('--base', MCP 'base') is not a commit of the repo as it is now; nothing is fetched and nothing is made.</summary>
    public static readonly ErrorDefinition WorktreeBaseUnknown = new("SND-WT-008", ErrorKind.NotFound, "The base is not a commit of the repo");

    /// <summary>SND-WT-009: the worktree registry file is damaged or cannot be read, so no worktree write ran and the file was left untouched.</summary>
    public static readonly ErrorDefinition WorktreeRegistryUnusable = new("SND-WT-009", ErrorKind.Unavailable, "The worktree registry file is damaged or cannot be read");

    /// <summary>SND-WT-011: the worktree a launch would run in changes a Terraform root that another active worktree of the repo already changes (the collision radar, #5511 PR 4). Two applies on one state must not run side by side; the step fails and nothing starts. Overlaps in code files never block.</summary>
    public static readonly ErrorDefinition WorktreeTerraformRootClaimed = new("SND-WT-011", ErrorKind.Conflict, "Another worktree already changes this Terraform root");
}
