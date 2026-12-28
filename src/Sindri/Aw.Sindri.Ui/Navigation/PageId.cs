namespace Aw.Sindri.Ui.Navigation;

/// <summary>The app's pages (UI spec §3.3). Agents, Repos, Today and Automatic work are "not served yet" and have none.</summary>
internal enum PageId
{
    /// <summary>Needs you, Running and With you, Queued, and the health strip (the default).</summary>
    Home,

    /// <summary>The projects Sindri's work belongs to (Projects page spec §7). A tab, second after Home; G P and 'projects' open it.</summary>
    Projects,

    /// <summary>Items (screens spec §3, chord G Q).</summary>
    Work,

    /// <summary>The context lens stack (screens spec §4.4).</summary>
    Context,

    /// <summary>Live agent sessions (screens spec §4.5).</summary>
    Agents,

    /// <summary>Dependencies, services and health (screens spec §4.6).</summary>
    System,

    /// <summary>The names workflows and agents sign in by, and their status (PR 18a). A tab, after System; G O and the palette open it.</summary>
    Connections,

    /// <summary>The owner's PRs and the ones waiting on the owner (review page spec §6.1). The eighth tab, after System; G V opens it, its badge is the waiting count.</summary>
    Reviews,

    /// <summary>The background jobs Sindri ran (API P6). Not a tab: G J, the palette and System's Jobs link open it.</summary>
    Jobs,

    /// <summary>The memory stores agents read and write (PR 18a). Not a tab: G M, the palette, System's Memory link and a 'memory/&lt;name&gt;' link open it.</summary>
    Memory,

    /// <summary>The workflows, their runs and a run's detail, read-only (#2258 PR 17 part 1). A tab, third after Home and Projects (PR 17 part 2a); G W and the palette open it.</summary>
    Workflows,

    /// <summary>What each owner holds on disk (kind, name, size against its limit) with a Purge per owner (PR 18b). Not a tab: G R, the palette and System's Resources link open it.</summary>
    Resources,

    /// <summary>Every tracked worktree and the ones nobody tracks, with a Sweep and a Remove per row (boards PR 4, D13). Not a tab: the palette and System's Worktrees link open it.</summary>
    Worktrees,

    /// <summary>The page of an app that runs on this computer (issue 7046). Not a tab: the palette and System's Workshop link open it.</summary>
    Workshop,

    /// <summary>Local preferences only (⌘,).</summary>
    Settings,
}
