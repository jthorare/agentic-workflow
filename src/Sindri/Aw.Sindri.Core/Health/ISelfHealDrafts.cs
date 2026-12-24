using Aw.Kernel;

namespace Aw.Sindri.Core.Health;

/// <summary>The local self-heal drafts under '$AW_STATE_DIR/self-heal/drafts/' (Boards spec PR 9 item 3, Tier 2): one file per failure, never posted anywhere.</summary>
public interface ISelfHealDrafts
{
    /// <summary>Writes <paramref name="body"/> as the draft <paramref name="name"/> unless a draft of that name is already there; an existing draft is left as it is.</summary>
    /// <param name="name">The file name, from <see cref="SelfHealDraft.Name"/>.</param>
    /// <param name="body">The draft's text, already scrubbed.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Where the draft is and whether this call wrote it.</returns>
    public ValueTask<Result<SelfHealDraftSaved>> Save(string name, string body, CancellationToken cancellationToken);

    /// <summary>Counts the drafts in the folder and reads the newest one's time. It never fails: no folder is no drafts, and a folder that can't be listed is <see cref="SelfHealDraftsStatus.Unreadable"/>.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The count, the newest draft's time and the folder.</returns>
    public ValueTask<SelfHealDraftsStatus> Status(CancellationToken cancellationToken);
}
