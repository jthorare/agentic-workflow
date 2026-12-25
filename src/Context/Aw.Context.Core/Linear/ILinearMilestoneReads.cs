using Aw.Context.Core.Sources;
using Aw.Kernel;

namespace Aw.Context.Core.Linear;

/// <summary>Read-only live reads of Linear project milestones with the READ key (issue 6110).</summary>
public interface ILinearMilestoneReads
{
    /// <summary>Reads one project milestone and its issues, or null when missing or outside team scope.</summary>
    public ValueTask<Result<LinearMilestoneView?>> Milestone(LinearSettings settings, ExternalId milestoneId, CancellationToken cancellationToken);
}
