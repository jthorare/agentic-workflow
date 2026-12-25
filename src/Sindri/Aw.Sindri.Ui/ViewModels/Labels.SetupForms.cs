using System.Globalization;

namespace Aw.Sindri.Ui.ViewModels;

/// <summary>The app's own copy (<see cref="Labels"/>, continued): the setup checklist's repo form, the coding agents, and the map (setup spec §6). Plain words; a code never shows in a sentence.</summary>
internal static partial class Labels
{
    /// <summary>The coding agents the step connects, in the order the list shows them.</summary>
    internal static readonly IReadOnlyList<string> SetupAgentNames = ["Claude Code", "Codex", "Cursor"];

    /// <summary>The repo form's field label.</summary>
    internal const string SetupFolderLabel = "Folder";

    /// <summary>The folder chooser's button.</summary>
    internal const string SetupBrowse = "Browse";

    /// <summary>The folder chooser's title.</summary>
    internal const string SetupBrowseTitle = "Choose the top folder of a git checkout";

    /// <summary>The line over the repo form.</summary>
    internal const string SetupRepoBody = "Choose the top folder of a git checkout. Adding it saves your settings.";

    /// <summary>The note under the repo form.</summary>
    internal const string SetupRepoNote = "Linked worktrees resolve to their main checkout. If the folder is already added, or is inside Sindri's own folder, Sindri says so here and changes nothing.";

    /// <summary>The repo row while the add is on its way.</summary>
    internal const string SetupRepoAdding = "Adding the repository.";

    /// <summary>Under the folder field when nothing was entered.</summary>
    internal const string SetupRepoEmpty = "Choose or type a folder first.";

    /// <summary>Under the folder field when the add could not be started for a reason Sindri has no sentence for.</summary>
    internal const string SetupRepoFailed = "Couldn't add that folder just now. Try again in a moment.";

    /// <summary>SND-SETUP-001 in words.</summary>
    internal const string SetupErr001 = "That folder isn't a git checkout, or can't be read.";

    /// <summary>SND-SETUP-002 in words.</summary>
    internal const string SetupErr002 = "That repository is already added, or another repository has its name.";

    /// <summary>SND-SETUP-004 in words.</summary>
    internal const string SetupErr004 = "Add the repository first.";

    /// <summary>The agents list: connected.</summary>
    internal const string SetupAgentConnected = "Connected";

    /// <summary>The agents list: being connected now.</summary>
    internal const string SetupAgentConnecting = "Connecting";

    /// <summary>The agents list: reached but could not be connected.</summary>
    internal const string SetupAgentFailed = "Failed";

    /// <summary>The agent's name for the provider id the API serves ('claude', 'codex', 'cursor'); empty for one this build doesn't know.</summary>
    /// <param name="provider">The provider id.</param>
    /// <returns>The name.</returns>
    internal static string SetupAgentForProvider(string provider) => provider switch
    {
        "claude" => "Claude Code",
        "codex" => "Codex",
        "cursor" => "Cursor",
        _ => string.Empty,
    };

    /// <summary>The agents list: not reached yet.</summary>
    internal const string SetupAgentNotStarted = "Not started";

    /// <summary>The fixed line under the agents list.</summary>
    internal const string SetupTrustOnce = "Codex and Cursor will each ask you to trust the folder once.";

    /// <summary>The second fixed line under the agents list.</summary>
    internal const string SetupAgentsNote = "Only this repository, never your whole account. Skipped automatically if a coding agent isn't installed.";

    /// <summary>The agents row after Connect started a registration.</summary>
    internal const string SetupMcpAgain = "Connecting your coding agents.";

    /// <summary>The agents row when Connect could not start.</summary>
    internal const string SetupMcpFailed = "Couldn't connect your coding agents just now. Try again in a moment.";

    /// <summary>The map's line under its error: Sindri keeps trying.</summary>
    internal const string SetupMapRetries = "Sindri also retries on its own with longer waits.";

    /// <summary>"Stopped at 40 of 100".</summary>
    internal static string SetupMapStopped(int done, int total) => string.Create(CultureInfo.InvariantCulture, $"Stopped at {done} of {total}.");

    /// <summary>A refusal of one of Sindri's own steps (SND-AUTH-002) in words.</summary>
    internal const string SetupAuthRefused = "Sindri's own steps can't answer this.";

    /// <summary>Under the form when the profile changed while Sindri was writing it (SND-PROFILE-002).</summary>
    internal const string SetupProfileChanged = "The profile changed while Sindri was writing it. Try again.";

    /// <summary>A setup refusal's code as a sentence the person can act on; null for a code with no words here.</summary>
    /// <param name="code">The error code.</param>
    /// <returns>The sentence, or null.</returns>
    internal static string? SetupRefusal(string code) => code switch
    {
        "SND-SETUP-001" => SetupErr001,
        "SND-SETUP-002" => SetupErr002,
        "SND-SETUP-004" => SetupErr004,
        "SND-PROFILE-002" => SetupProfileChanged,
        "SND-AUTH-002" => SetupAuthRefused,
        _ => null,
    };

    /// <summary>The accessible name of an agent's line.</summary>
    internal static string SetupAgentName(string agent, string word) => agent + ", " + word.ToLowerInvariant();

    /// <summary>Stops a running repo scan.</summary>
    internal const string SetupScanStop = "Stop scan";

    /// <summary>Retries a failed or partial repo scan.</summary>
    internal const string SetupScanRetry = "Retry";

    /// <summary>Picks another folder to scan for git repos.</summary>
    internal const string SetupScanOtherFolder = "Look in another folder…";

    /// <summary>The folder chooser's title when picking a scan root.</summary>
    internal const string SetupScanFolderTitle = "Choose a folder under your home to scan";

    /// <summary>Chip on a repo the connected GitHub account worked on lately.</summary>
    internal const string SetupScanKnown = "known";

    /// <summary>Chip on a repo the profile already names.</summary>
    internal const string SetupScanAdded = "added";

    /// <summary>Subtitle on a repo with no origin remote.</summary>
    internal const string SetupScanNoRemote = "no remote";

    /// <summary>Notice when the GitHub read behind known repos failed.</summary>
    internal const string SetupScanKnownFailed = "Couldn't read your GitHub repos, so none came pre-ticked.";

    /// <summary>SND-SETUP-008 in words.</summary>
    internal const string SetupScanBadRoot = "That folder is outside your home folder, missing, or can't be read.";

    /// <summary>When the repo scan failed for another reason.</summary>
    internal const string SetupScanFailed = "Couldn't scan for repositories just now. Try again or type a folder below.";

    /// <summary>Hint above the folder fallback and drop zone.</summary>
    internal const string SetupScanDropHint = "Or drop a folder here, or type its path below.";

    /// <summary>"worktrees: 3".</summary>
    internal static string SetupScanWorktrees(int count) => string.Create(CultureInfo.InvariantCulture, $"worktrees: {count}");

    /// <summary>Status line while scanning.</summary>
    internal static string SetupScanning(string root, int found) =>
        found == 0
            ? $"Scanning {root} · 3 levels…"
            : string.Create(CultureInfo.InvariantCulture, $"Scanning {root} · 3 levels · {found} {(found == 1 ? "repo" : "repos")} so far");

    /// <summary>Status line once the scan finishes with repos.</summary>
    internal static string SetupScanDone(string root, int folders, int repos) =>
        string.Create(CultureInfo.InvariantCulture, $"{repos} {(repos == 1 ? "repo" : "repos")} under {root}, 3 levels deep ({folders} {(folders == 1 ? "folder" : "folders")})");

    /// <summary>Status line once the scan finishes with no repos.</summary>
    internal static string SetupScanNone(string root) => $"No git repos under {root}, 3 levels deep.";

    /// <summary>Status line when the person stopped the scan early.</summary>
    internal static string SetupScanStopped(int found) =>
        string.Create(CultureInfo.InvariantCulture, $"Scan stopped · {found} {(found == 1 ? "repo" : "repos")} found");

    /// <summary>Footer count of ticked repos.</summary>
    internal static string SetupScanSelection(int ticked, int available) =>
        string.Create(CultureInfo.InvariantCulture, $"{ticked} of {available} ticked · worktrees fold into their main checkout");

    /// <summary>Primary Add button text when one or more scanned repos are ticked.</summary>
    internal static string SetupAddCount(int count) =>
        string.Create(CultureInfo.InvariantCulture, $"Add {count} {(count == 1 ? "repo" : "repos")}");

    /// <summary>Row note while adding multiple repos.</summary>
    internal static string SetupReposAdding(int count) =>
        string.Create(CultureInfo.InvariantCulture, $"Adding {count} repositories.");

    /// <summary>Row note when some ticked repos were added and others failed.</summary>
    internal static string SetupReposAddingPartial(int added, int failed) =>
        string.Create(CultureInfo.InvariantCulture, $"Adding {added} {(added == 1 ? "repository" : "repositories")}; {failed} couldn't be added.");

    /// <summary>A scan refusal code as plain words; null when not mapped.</summary>
    /// <param name="code">The error code.</param>
    /// <returns>The sentence, or null.</returns>
    internal static string? SetupScanRefusal(string code) => code switch
    {
        "SND-SETUP-008" => SetupScanBadRoot,
        "SND-AUTH-002" => SetupAuthRefused,
        _ => null,
    };
}
