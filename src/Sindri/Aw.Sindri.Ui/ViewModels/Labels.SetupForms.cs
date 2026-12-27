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

    internal const string SetupScanStop = "Stop scan";
    internal const string SetupScanRetry = "Retry";
    internal const string SetupScanAgain = "Scan for repos";
    internal const string SetupRepoStillAdding = "Sindri is still adding this folder. Check again in a moment.";
    internal const string SetupScanOtherFolder = "Look in another folder…";
    internal const string SetupScanFolderTitle = "Choose a folder under your home to scan";
    internal const string SetupScanKnown = "known";
    internal const string SetupScanAdded = "added";
    internal const string SetupScanNoRemote = "no remote";
    internal const string SetupScanKnownFailed = "Couldn't read your GitHub repos, so none came pre-ticked.";
    internal const string SetupScanBadRoot = "That folder is outside your home folder, missing, or can't be read.";
    internal const string SetupScanFailed = "Couldn't scan for repositories just now. Try again or type a folder below.";
    internal static string SetupScanWorktrees(int count) => string.Create(CultureInfo.InvariantCulture, $"worktrees: {count}");
    internal static string SetupScanning(string root, int found) => found == 0 ? $"Scanning {root} · 3 levels…" : string.Create(CultureInfo.InvariantCulture, $"Scanning {root} · 3 levels · {found} {(found == 1 ? "repo" : "repos")} so far");
    internal static string SetupScanDone(string root, int folders, int repos) => string.Create(CultureInfo.InvariantCulture, $"{repos} {(repos == 1 ? "repo" : "repos")} under {root}, 3 levels deep ({folders} {(folders == 1 ? "folder" : "folders")})");
    internal static string SetupScanNone(string root) => $"No git repos under {root}, 3 levels deep.";
    internal static string SetupScanStopped(int found) => string.Create(CultureInfo.InvariantCulture, $"Scan stopped · {found} {(found == 1 ? "repo" : "repos")} found");
    internal static string SetupScanSelection(int ticked, int available) => string.Create(CultureInfo.InvariantCulture, $"{ticked} of {available} ticked · worktrees fold into their main checkout");
    internal static string SetupAddCount(int count) => string.Create(CultureInfo.InvariantCulture, $"Add {count} {(count == 1 ? "repo" : "repos")}");
    internal static string SetupReposAdding(int count) => string.Create(CultureInfo.InvariantCulture, $"Adding {count} repositories.");
    internal static string SetupReposAddingPartial(int added, int failed) => string.Create(CultureInfo.InvariantCulture, $"Adding {added} {(added == 1 ? "repository" : "repositories")}; {failed} couldn't be added.");
    internal static string SetupReposUnfinished(int added, int failed, string pending, IReadOnlyList<string> notTried) => string.Create(CultureInfo.InvariantCulture, $"Added {added}. {(failed > 0 ? $"{failed} couldn't be added. " : string.Empty)}No result yet for {pending}.{(notTried.Count > 0 ? $" Not tried: {string.Join(", ", notTried)}." : string.Empty)}");
    internal static string? SetupScanRefusal(string code) => code switch { "SND-SETUP-008" => SetupScanBadRoot, "SND-AUTH-002" => SetupAuthRefused, _ => null };
}
