using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop;

/// <summary>Drafts the workshop file of a checkout from its files, and writes a draft that a person read (issue 6114).</summary>
public interface IWorkshopDrafts
{
    /// <summary>Reads the checkout's files and drafts the steps. It runs nothing and copies no setting's value.</summary>
    /// <param name="worktree">The checkout.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The draft, or why there is none.</returns>
    public ValueTask<Result<WorkshopDraft>> Draft(string worktree, CancellationToken cancellationToken);

    /// <summary>Writes the steps as the checkout's workshop file. It never replaces a file.</summary>
    /// <param name="worktree">The checkout.</param>
    /// <param name="plan">The steps the person read.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The path of the new file, or why nothing was written.</returns>
    public ValueTask<Result<string>> Write(string worktree, WorkshopPlan plan, CancellationToken cancellationToken);
}
