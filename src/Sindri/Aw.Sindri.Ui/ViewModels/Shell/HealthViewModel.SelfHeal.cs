using Aw.Sindri.Ui.Api;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>
/// The System page's self-heal line and the "a draft was written" signal (<see cref="HealthViewModel"/>, continued; #5152). The line is what the
/// status says: how many drafts, the newest one's time, the folder. The signal fires once per new draft: the first readable answer after the app
/// opened only sets the mark (drafts from before are no news), and a later answer fires only when its newest time is past the mark.
/// </summary>
internal sealed partial class HealthViewModel
{
    private bool _selfHealRead;
    private DateTimeOffset? _selfHealNewest;

    /// <summary>The line; empty while there is nothing to say.</summary>
    public string SelfHealLine
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(ShowSelfHealLine));
        }
    } = string.Empty;

    /// <summary>True while the line shows: a draft is in the folder or the folder can't be read, and the cards show (with no answer to put in them there is no line either).</summary>
    public bool ShowSelfHealLine => SelfHealLine.Length > 0 && ShowOverviewCards;

    /// <summary>A draft was written while the app was open; the shell shows the toast.</summary>
    internal event EventHandler<SelfHealDraftWrittenEventArgs>? SelfHealDraftWritten;

    // A status' self-heal part; null means no drafts.
    private void ShowSelfHeal(SelfHealView? drafts)
    {
        SelfHealLine = drafts switch
        {
            null or { Count: <= 0, Unreadable: false } => string.Empty,
            { Unreadable: true } => Labels.SelfHealUnreadable(drafts.Folder),
            _ => Labels.SelfHealDrafts(drafts.Count, drafts.NewestAt, drafts.Folder),
        };
        if (drafts is { Unreadable: true })
        {
            return;   // not known: the mark waits for an answer that lists the folder
        }

        var newest = drafts is { Count: > 0 } ? drafts.NewestAt : null;
        var isNews = _selfHealRead && newest is { } at && (_selfHealNewest is not { } mark || at > mark);
        _selfHealRead = true;
        if (newest is { } seen && (_selfHealNewest is not { } old || seen > old))
        {
            _selfHealNewest = seen;   // the mark only moves forward, so deleting the newest draft makes no older one news
        }

        if (isNews && drafts is not null)
        {
            SelfHealDraftWritten?.Invoke(this, new SelfHealDraftWrittenEventArgs(drafts.Folder));
        }
    }
}
