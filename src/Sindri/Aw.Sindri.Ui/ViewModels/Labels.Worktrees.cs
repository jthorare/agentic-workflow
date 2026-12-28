using System.Globalization;
using Aw.Kernel;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the Worktrees page (boards PR 4, D13). Never a served sentence.</summary>
internal static partial class Labels
{
    /// <summary>The code of a worktree left as it is because it has uncommitted, untracked or unpushed work.</summary>
    internal const string WorktreeDirtyCode = "SND-WT-004";

    /// <summary>The code of a call Sindri refuses from this caller.</summary>
    internal const string WorktreeAuthCode = "SND-AUTH-002";

    /// <summary>The page's name (it is not a tab: the palette and System's link open it).</summary>
    internal const string WorktreesPage = "Worktrees";

    /// <summary>The page before its first answer.</summary>
    internal const string ReadingWorktrees = "Reading worktrees…";

    /// <summary>The page with no worktree.</summary>
    internal const string WorktreesEmpty = "No worktrees. Sindri tracks none, and git lists no extra one.";

    /// <summary>The page's one-line purpose.</summary>
    internal const string WorktreesPurpose = "Every worktree Sindri tracks, then the ones nobody tracks. Sweep removes the tracked ones that are clean and merged. Nothing is ever forced.";

    /// <summary>System's link to the Worktrees page.</summary>
    internal const string WorktreesLink = "Worktrees";

    /// <summary>The link's accessible name: its visible words first.</summary>
    internal const string WorktreesLinkName = "Worktrees, opens the Worktrees page";

    /// <summary>The Sweep action at rest.</summary>
    internal const string WorktreeSweep = "Sweep";

    /// <summary>The Sweep action while the dry run is on its way.</summary>
    internal const string WorktreeSweepChecking = "Checking…";

    /// <summary>The Sweep action while the sweep removes.</summary>
    internal const string WorktreeSweeping = "Sweeping…";

    /// <summary>The Sweep action's accessible name at rest.</summary>
    internal const string WorktreeSweepName = "Sweep, lists the clean and merged worktrees first";

    /// <summary>The sweep's confirm button.</summary>
    internal const string WorktreeSweepConfirm = "Confirm";

    /// <summary>The sweep confirm's accessible name.</summary>
    internal const string WorktreeSweepConfirmName = "Confirm the sweep";

    /// <summary>The button that backs out of a question.</summary>
    internal const string WorktreeKeep = "Keep";

    /// <summary>The sweep Keep's accessible name.</summary>
    internal const string WorktreeSweepKeepName = "Keep every worktree";

    /// <summary>A dry run that found nothing.</summary>
    internal const string WorktreeSweepNothing = "Nothing to sweep. No tracked worktree is clean and merged.";

    /// <summary>The per-row Remove action.</summary>
    internal const string WorktreeRemove = "Remove";

    /// <summary>The per-row confirm button.</summary>
    internal const string WorktreeRemoveConfirm = "Remove now";

    /// <summary>The per-row action that opens the bound session.</summary>
    internal const string WorktreeOpenInRex = "Open in Rex";

    /// <summary>Why Open in Rex is off.</summary>
    internal const string WorktreeNoSession = "No session is bound to this worktree";

    /// <summary>A worktree the manager made.</summary>
    internal const string WorktreeTracked = "Tracked";

    /// <summary>A worktree nobody tracks.</summary>
    internal const string WorktreeUntracked = "Untracked";

    /// <summary>The dirty badge.</summary>
    internal const string WorktreeDirty = "Uncommitted changes";

    /// <summary>The dirty badge of a worktree the server could not read within its time limit: what it holds is unknown, and it is treated as having changes.</summary>
    internal const string WorktreeNotRead = "Not read in time";

    /// <summary>The badge of a worktree the server has not read yet.</summary>
    internal const string WorktreeReading = "Reading…";

    /// <summary>When the row's state was read ("Read 14:32").</summary>
    /// <param name="at">The time, in the zone the page shows.</param>
    /// <returns>The words.</returns>
    internal static string WorktreeReadAt(DateTimeOffset at) => string.Create(CultureInfo.InvariantCulture, $"Read {at:HH:mm}");

    /// <summary>The badge of a worktree whose remove is still running.</summary>
    internal const string WorktreeRemoving = "Being removed";

    /// <summary>What "Not read in time" means, for the badge's tip and for assistive tech.</summary>
    internal const string WorktreeNotReadTip = "Git took too long here. Sindri treats this worktree as having changes until it can read it.";

    /// <summary>The line above the list when some worktrees could not be read: "2 worktrees were not read in time. Sindri treats them as having changes."</summary>
    /// <param name="count">How many were not read.</param>
    /// <param name="unreadRepos">Repos whose untracked trees are missing from this result.</param>
    /// <returns>The words, empty when all reads completed.</returns>
    internal static string WorktreesNotRead(int count, IReadOnlyList<string>? unreadRepos = null)
    {
        var tracked = UnreadTrees(count);
        return unreadRepos is { Count: > 0 }
            ? (tracked.Length == 0 ? string.Empty : tracked + " ") + "Git timed out listing untracked worktrees in " + string.Join(", ", unreadRepos) + "."
            : tracked;
    }

    private static string UnreadTrees(int count) => count switch
    {
        0 => string.Empty,
        1 => "1 worktree was not read in time. Sindri treats it as having changes.",
        _ => string.Create(CultureInfo.InvariantCulture, $"{count} worktrees were not read in time. Sindri treats them as having changes."),
    };

    /// <summary>The badge of a record whose folder is gone.</summary>
    internal const string WorktreeMissing = "Folder gone";

    /// <summary>The badge of a worktree a sweep would remove.</summary>
    internal const string WorktreeReclaimable = "Clean and merged";

    /// <summary>A worktree with no branch name.</summary>
    internal const string WorktreeNoBranch = "No branch";

    /// <summary>The head: "3 worktrees" when Sindri tracks them all, else "3 tracked · 2 untracked" (never a total that counts the untracked ones twice).</summary>
    /// <param name="tracked">How many worktrees Sindri tracks.</param>
    /// <param name="untracked">How many nobody tracks.</param>
    /// <returns>The words.</returns>
    internal static string WorktreesHead(int tracked, int untracked) => untracked > 0
        ? string.Create(CultureInfo.InvariantCulture, $"{tracked} tracked · {untracked} untracked")
        : WorktreesCount(tracked);

    /// <summary>How many rows the list has: "410 worktrees".</summary>
    /// <param name="count">How many.</param>
    /// <returns>The words.</returns>
    internal static string WorktreesCount(int count) => Count(count, "worktree", "worktrees");

    /// <summary>Which row of the list this is: "12 of 410".</summary>
    /// <param name="place">The row, counted from 1.</param>
    /// <param name="count">How many rows there are.</param>
    /// <returns>The words.</returns>
    internal static string WorktreePlace(int place, int count) => string.Create(CultureInfo.InvariantCulture, $"{place} of {count}");

    /// <summary>The disk line: "Disk use 3.4 GB".</summary>
    /// <param name="size">The size in words.</param>
    /// <returns>The words.</returns>
    internal static string WorktreesDisk(string size) => "Disk use " + size;

    /// <summary>One repo against the cap: "agentic-workflow 12/12".</summary>
    /// <param name="repo">The repo.</param>
    /// <param name="used">Its tracked worktrees.</param>
    /// <param name="cap">The cap.</param>
    /// <returns>The words.</returns>
    internal static string WorktreeCapOf(string repo, int used, int cap) => string.Create(CultureInfo.InvariantCulture, $"{repo} {used}/{cap}");

    /// <summary>The cap line: "Active worktrees: agentic-workflow 12/12 · web 3/12", with what to do when a repo is full.</summary>
    /// <param name="repos">Each repo against the cap.</param>
    /// <param name="full">True when a repo is at the cap.</param>
    /// <returns>The words.</returns>
    internal static string WorktreeCap(IEnumerable<string> repos, bool full) =>
        "Active worktrees: " + string.Join(" · ", repos) + (full ? ". A full repo can't take a new one: remove or sweep first." : string.Empty);

    /// <summary>The kind line: "Tracked · git", "Untracked · .claude/worktrees".</summary>
    /// <param name="tracked">True when the manager made it.</param>
    /// <param name="source">Where it comes from.</param>
    /// <returns>The words.</returns>
    internal static string WorktreeKind(bool tracked, string source) => (tracked ? WorktreeTracked : WorktreeUntracked) + " · " + source;

    /// <summary>A pull request's state: "PR open".</summary>
    /// <param name="state">The state as served.</param>
    /// <returns>The words.</returns>
    internal static string WorktreePr(string state) => "PR " + state;

    /// <summary>The sweep's question after the dry run: "Remove 3 clean, merged worktrees?"</summary>
    /// <param name="count">How many would go.</param>
    /// <returns>The words.</returns>
    internal static string WorktreeSweepAsk(int count) =>
        string.Create(CultureInfo.InvariantCulture, $"Remove {count} clean, merged {(count == 1 ? "worktree" : "worktrees")}? Their branches stay.");

    /// <summary>A sweep that ran: "Removed 2 worktrees. Kept 1."</summary>
    /// <param name="removed">How many went.</param>
    /// <param name="kept">How many it kept.</param>
    /// <returns>The words.</returns>
    internal static string WorktreeSwept(int removed, int kept) =>
        string.Create(CultureInfo.InvariantCulture, $"Removed {removed} {(removed == 1 ? "worktree" : "worktrees")}.") + (kept > 0 ? string.Create(CultureInfo.InvariantCulture, $" Kept {kept}.") : string.Empty);

    /// <summary>One worktree a sweep kept: "wt_ab12: has changes · SND-WT-004".</summary>
    /// <param name="worktreeId">Its id.</param>
    /// <param name="code">The code.</param>
    /// <param name="reason">Why.</param>
    /// <returns>The words.</returns>
    internal static string WorktreeSweepKept(string worktreeId, string code, string reason) => $"{worktreeId}: {reason} · {code}";

    /// <summary>The per-row question, naming the worktree.</summary>
    /// <param name="name">The worktree's name.</param>
    /// <returns>The words.</returns>
    internal static string WorktreeRemoveAsk(string name) => $"Remove the worktree {name}? Its branch stays.";

    /// <summary>A remove that worked: "Removed boards/ui."</summary>
    /// <param name="name">The worktree's name.</param>
    /// <returns>The words.</returns>
    internal static string WorktreeRemoved(string name) => $"Removed {name}.";

    /// <summary>An action's accessible name: "Remove boards/ui".</summary>
    /// <param name="action">The action's visible words.</param>
    /// <param name="name">The worktree's name.</param>
    /// <returns>The words.</returns>
    internal static string WorktreeActionName(string action, string name) => action + " " + name;

    /// <summary>A read that failed: the reason follows. The rows stay.</summary>
    /// <param name="error">The failure.</param>
    /// <returns>The words.</returns>
    internal static string WorktreesFailed(Error error) => "Couldn't read the worktrees just now. " + InstanceRefused(error);

    /// <summary>The error banner of a remove or a sweep: its own words for a dirty worktree (SND-WT-004) and for a refused caller (SND-AUTH-002), the lead and the reason for the rest.</summary>
    /// <param name="lead">What failed ("Couldn't remove the worktree.").</param>
    /// <param name="error">The failure.</param>
    /// <returns>The words.</returns>
    internal static string WorktreeRefused(string lead, Error error) => error.Code switch
    {
        WorktreeDirtyCode => "Left as it is: the worktree has uncommitted, untracked or unpushed work. Commit or push it, then try again. " + InstanceRefused(error),
        WorktreeAuthCode => "Sindri refused this: the caller is not allowed to do it. " + InstanceRefused(error),
        _ => lead + " " + InstanceRefused(error),
    };

    /// <summary>The lead of a remove that failed.</summary>
    internal const string WorktreeRemoveFailed = "Couldn't remove the worktree.";

    /// <summary>The lead of a sweep that failed.</summary>
    internal const string WorktreeSweepFailed = "Couldn't sweep the worktrees.";

    /// <summary>The banner when a sweep kept worktrees that turned dirty.</summary>
    /// <param name="kept">Each kept worktree in words.</param>
    /// <returns>The words.</returns>
    internal static string WorktreeSweepKeptDirty(IEnumerable<string> kept) => "Left as they are: these worktrees have uncommitted, untracked, ignored or unpushed work. " + string.Join("; ", kept);
}
