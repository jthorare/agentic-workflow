using Aw.Kernel;

namespace Aw.Sindri.Core.Workshop;

/// <summary>Port: the workshop file of a worktree.</summary>
public interface IWorkshopFiles
{
    /// <summary>Reads and checks the file, new each time.</summary>
    /// <param name="worktree">The worktree's absolute path.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The plan; SND-WORKSHOP-001 without a file; SND-WORKSHOP-002 for one that breaks a rule or can't be read.</returns>
    public ValueTask<Result<WorkshopPlan>> Read(string worktree, CancellationToken cancellationToken);

    /// <summary>A path with its links resolved, so two spellings of one folder are equal.</summary>
    /// <param name="path">An absolute path.</param>
    /// <returns>The path, without a separator at its end.</returns>
    public string Normal(string path);
}
