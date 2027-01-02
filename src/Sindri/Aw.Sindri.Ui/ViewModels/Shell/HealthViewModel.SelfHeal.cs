using Aw.Sindri.Contracts;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>
/// The System page's self-heal line and the "a draft was written" signal (<see cref="HealthViewModel"/>, continued; #5152). The line is what the
/// status says: how many drafts, the newest one's time, the folder. The signal fires once per new draft: when the newest time is past the mark, which
/// starts at the time the app opened and only moves forward. So a draft from before the app opened is no news, and one written while Sindri was down
/// and the app was open is news on the first status that carries it.
/// </summary>
internal sealed partial class HealthViewModel
{
    private DateTimeOffset _selfHealSeen = clock.GetUtcNow();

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
    internal event EventHandler? SelfHealDraftWritten;

    // A status' self-heal part; null means no drafts.
    private void ShowSelfHeal(SelfHealView? drafts)
    {
        SelfHealLine = drafts switch
        {
            null => string.Empty,
            { Unreadable: true } => Labels.SelfHealUnreadable(drafts.Folder),
            _ => Labels.SelfHealDrafts(drafts.Count, drafts.NewestAt, drafts.Folder),
        };
        if (drafts?.NewestAt is { } newest && newest > _selfHealSeen)
        {
            _selfHealSeen = newest;   // only forward, so deleting the newest draft makes no older one news
            SelfHealDraftWritten?.Invoke(this, EventArgs.Empty);
        }
    }
}
