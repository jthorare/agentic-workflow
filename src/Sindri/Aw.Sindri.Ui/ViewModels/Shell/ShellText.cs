namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>
/// The app's own copy (<see cref="Labels"/>) as the views bind it: compiled bindings resolve public members only, and the
/// labels stay internal, so each view model hands its view this instance as its Text.
/// </summary>
internal sealed class ShellText
{
    /// <summary>The one instance.</summary>
    internal static ShellText Instance { get; } = new();

    /// <summary>Makes the copy for a platform.</summary>
    /// <param name="macOS">Whether the app runs on macOS; null asks the OS.</param>
    internal ShellText(bool? macOS = null)
    {
        ShowCommandIcon = macOS ?? OperatingSystem.IsMacOS();
        SearchKey = ShowCommandIcon ? Labels.SearchKey : Labels.SearchKeyCtrl;
        SearchTip = Labels.Search + " (" + SearchKey + ")";
        SearchKeyModifier = ShowCommandIcon ? string.Empty : Labels.SearchKeyModifier;
    }

    /// <summary>True when the search keycap draws the Command icon (macOS); elsewhere it draws <see cref="SearchKeyModifier"/>.</summary>
    public bool ShowCommandIcon { get; }

    /// <summary>The words before the keycap's letter where there is no Command icon: "Ctrl+".</summary>
    public string SearchKeyModifier { get; }

    /// <summary>U2's copy: the queue and the item sheet.</summary>
    public Item.ItemText Items { get; } = Item.ItemText.Instance;

    /// <summary><see cref="Labels.ActionsCard"/>.</summary>
    public string ActionsCard { get; } = Labels.ActionsCard;

    /// <summary><see cref="Labels.Back"/>.</summary>
    public string Back { get; } = Labels.Back;

    /// <summary><see cref="Labels.CloseSheet"/>.</summary>
    public string CloseSheet { get; } = Labels.CloseSheet;

    /// <summary><see cref="Labels.CloseSheetName"/>.</summary>
    public string CloseSheetName { get; } = Labels.CloseSheetName;

    /// <summary><see cref="Labels.Connecting"/>.</summary>
    public string Connecting { get; } = Labels.Connecting;

    /// <summary><see cref="Labels.ControlPlaneCard"/>.</summary>
    public string ControlPlaneCard { get; } = Labels.ControlPlaneCard;

    /// <summary><see cref="Labels.JobsLink"/>.</summary>
    public string JobsLink { get; } = Labels.JobsLink;

    /// <summary><see cref="Labels.MemoryPageName"/>.</summary>
    public string MemoryPage { get; } = Labels.MemoryPageName;

    /// <summary><see cref="Labels.MemoryLink"/>.</summary>
    public string MemoryLink { get; } = Labels.MemoryLink;

    /// <summary><see cref="Labels.MemoryLinkName"/>.</summary>
    public string MemoryLinkName { get; } = Labels.MemoryLinkName;

    /// <summary><see cref="Labels.ResourcesLink"/>.</summary>
    public string ResourcesLink { get; } = Labels.ResourcesLink;

    /// <summary><see cref="Labels.ResourcesLinkName"/>.</summary>
    public string ResourcesLinkName { get; } = Labels.ResourcesLinkName;

    /// <summary><see cref="Labels.WorktreesLink"/>.</summary>
    public string WorktreesLink { get; } = Labels.WorktreesLink;

    /// <summary><see cref="Labels.WorktreesLinkName"/>.</summary>
    public string WorktreesLinkName { get; } = Labels.WorktreesLinkName;

    /// <summary><see cref="Labels.JobsLinkName"/>.</summary>
    public string JobsLinkName { get; } = Labels.JobsLinkName;

    /// <summary><see cref="Labels.GoKey"/>.</summary>
    public string GoKey { get; } = Labels.GoKey;

    /// <summary><see cref="Labels.Health"/>.</summary>
    public string Health { get; } = Labels.Health;

    /// <summary><see cref="Labels.HealthPanel"/>.</summary>
    public string HealthPanel { get; } = Labels.HealthPanel;

    /// <summary><see cref="Labels.Work"/>.</summary>
    public string Work { get; } = Labels.Work;

    /// <summary><see cref="Labels.Context"/>.</summary>
    public string Context { get; } = Labels.Context;

    /// <summary><see cref="Labels.Agents"/>.</summary>
    public string Agents { get; } = Labels.Agents;

    /// <summary><see cref="Labels.System"/>.</summary>
    public string System { get; } = Labels.System;

    /// <summary>What the Work page waits for (<see cref="Labels.ArrivesWith"/>).</summary>
    public string ArrivesWork { get; } = Labels.ArrivesWork;

    /// <summary>What the Context page waits for (<see cref="Labels.ArrivesWith"/>).</summary>
    public string ArrivesContext { get; } = Labels.ArrivesContext;

    /// <summary><see cref="Labels.Home"/>.</summary>
    public string Home { get; } = Labels.Home;

    /// <summary><see cref="Labels.Projects"/>.</summary>
    public string Projects { get; } = Labels.Projects;

    /// <summary><see cref="Labels.LastEventCard"/>.</summary>
    public string LastEventCard { get; } = Labels.LastEventCard;

    /// <summary><see cref="Labels.LeaseCard"/>.</summary>
    public string LeaseCard { get; } = Labels.LeaseCard;

    /// <summary><see cref="Labels.LooksAgain"/>.</summary>
    public string LooksAgain { get; } = Labels.LooksAgain;

    /// <summary><see cref="Labels.MarkAllSeen"/>.</summary>
    public string MarkAllSeen { get; } = Labels.MarkAllSeen;

    /// <summary><see cref="Labels.Undo"/>.</summary>
    public string Undo { get; } = Labels.Undo;

    /// <summary><see cref="Labels.ToastRegion"/>.</summary>
    public string ToastRegion { get; } = Labels.ToastRegion;

    /// <summary><see cref="Labels.ToastUndoName"/>.</summary>
    public string ToastUndoName { get; } = Labels.ToastUndoName;

    /// <summary><see cref="Labels.UndoMarkAllSeen"/>.</summary>
    public string UndoMarkAllSeen { get; } = Labels.UndoMarkAllSeen;

    /// <summary><see cref="Labels.NeedsYouRetry"/>.</summary>
    public string NeedsYouRetry { get; } = Labels.NeedsYouRetry;

    /// <summary><see cref="Labels.RunningReadFailed"/>.</summary>
    public string RunningReadFailed { get; } = Labels.RunningReadFailed;

    /// <summary><see cref="Labels.QueuedReadFailed"/>.</summary>
    public string QueuedReadFailed { get; } = Labels.QueuedReadFailed;

    /// <summary><see cref="Labels.RetryNeedsYou"/>.</summary>
    public string RetryNeedsYou { get; } = Labels.RetryNeedsYou;

    /// <summary><see cref="Labels.RetryRunning"/>.</summary>
    public string RetryRunning { get; } = Labels.RetryRunning;

    /// <summary><see cref="Labels.RetryQueued"/>.</summary>
    public string RetryQueued { get; } = Labels.RetryQueued;

    /// <summary><see cref="Labels.RetryHealth"/>.</summary>
    public string RetryHealth { get; } = Labels.RetryHealth;

    /// <summary><see cref="Labels.NeedsYouPanel"/>.</summary>
    public string NeedsYouPanel { get; } = Labels.NeedsYouPanel;

    /// <summary><see cref="Labels.NoServices"/>.</summary>
    public string NoServices { get; } = Labels.NoServices;

    /// <summary><see cref="Labels.NotRunning"/>.</summary>
    public string NotRunning { get; } = Labels.NotRunning;

    /// <summary><see cref="Labels.RestartSindri"/>.</summary>
    public string RestartSindri { get; } = Labels.RestartSindri;

    /// <summary><see cref="Labels.NotResponding"/>.</summary>
    public string NotResponding { get; } = Labels.NotResponding;

    /// <summary><see cref="Labels.NotServedYet"/>.</summary>
    public string NotServedYet { get; } = Labels.NotServedYet;

    /// <summary><see cref="Labels.Pages"/>.</summary>
    public string Pages { get; } = Labels.Pages;

    /// <summary><see cref="Labels.ProfileCard"/>.</summary>
    public string ProfileCard { get; } = Labels.ProfileCard;

    /// <summary><see cref="Labels.QueuedPanel"/>.</summary>
    public string QueuedPanel { get; } = Labels.QueuedPanel;

    /// <summary><see cref="Labels.Refresh"/>.</summary>
    public string Refresh { get; } = Labels.Refresh;

    /// <summary><see cref="Labels.RunningPanel"/>.</summary>
    public string RunningPanel { get; } = Labels.RunningPanel;

    /// <summary><see cref="Labels.Search"/>.</summary>
    public string Search { get; } = Labels.Search;

    /// <summary><see cref="Labels.SearchPlaceholder"/>.</summary>
    public string SearchPlaceholder { get; } = Labels.SearchPlaceholder;

    /// <summary>The search field's tooltip: its name and the shortcut, so the folded icon keeps the hint.</summary>
    public string SearchTip { get; }

    /// <summary>The key chip as a screen reader says it: "⌘K" on macOS, "Ctrl+K" elsewhere.</summary>
    public string SearchKey { get; }

    /// <summary><see cref="Labels.SearchKeyLetter"/>.</summary>
    public string SearchKeyLetter { get; } = Labels.SearchKeyLetter;

    /// <summary><see cref="Labels.Stale"/>.</summary>
    public string Stale { get; } = Labels.Stale;

    /// <summary><see cref="Labels.Sending"/>.</summary>
    public string Sending { get; } = Labels.Sending;

    /// <summary><see cref="Labels.Services"/>.</summary>
    public string Services { get; } = Labels.Services;

    /// <summary><see cref="Labels.ContextMapCard"/>.</summary>
    public string ContextMapCard { get; } = Labels.ContextMapCard;

    /// <summary><see cref="Labels.ServicesCard"/>.</summary>
    public string ServicesCard { get; } = Labels.ServicesCard;

    /// <summary><see cref="Labels.Settings"/>.</summary>
    public string Settings { get; } = Labels.Settings;

    /// <summary><see cref="Labels.Sheet"/>.</summary>
    public string Sheet { get; } = Labels.Sheet;

    /// <summary><see cref="Labels.Sindri"/>.</summary>
    public string Sindri { get; } = Labels.Sindri;

    /// <summary><see cref="Labels.StartFix"/>.</summary>
    public string StartFix { get; } = Labels.StartFix;

    /// <summary><see cref="Labels.StartIt"/>.</summary>
    public string StartIt { get; } = Labels.StartIt;

    /// <summary><see cref="Labels.Unreadable"/>.</summary>
    public string Unreadable { get; } = Labels.Unreadable;

    /// <summary><see cref="Labels.VersionMismatch"/>.</summary>
    public string VersionMismatch { get; } = Labels.VersionMismatch;

    /// <summary><see cref="Labels.VersionMismatchFix"/>.</summary>
    public string VersionMismatchFix { get; } = Labels.VersionMismatchFix;

    /// <summary><see cref="Labels.VersionMismatchFixLead"/>.</summary>
    public string VersionMismatchFixLead { get; } = Labels.VersionMismatchFixLead;
}
