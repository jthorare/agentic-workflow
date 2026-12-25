using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Kernel;

namespace Aw.Context.Testing.Linear;

/// <summary>In-memory <see cref="ILinearMilestoneReads"/> for unit tests (issue 6110).</summary>
public sealed class FakeLinearMilestoneReads : ILinearMilestoneReads
{
    private readonly Dictionary<ExternalId, LinearMilestoneView> _milestones = [];
    private readonly List<(LinearSettings Settings, ExternalId MilestoneId)> _calls = [];

    /// <summary>When set, every read fails with this error.</summary>
    public Error? Failure { get; set; }

    /// <summary>Every read received, in order.</summary>
    public IReadOnlyList<(LinearSettings Settings, ExternalId MilestoneId)> Calls => _calls;

    /// <summary>Seeds a milestone to be answered by its id.</summary>
    /// <param name="milestone">The milestone.</param>
    public void Seed(LinearMilestoneView milestone)
    {
        ArgumentNullException.ThrowIfNull(milestone);
        _milestones[milestone.Id] = milestone;
    }

    /// <inheritdoc />
    public ValueTask<Result<LinearMilestoneView?>> Milestone(LinearSettings settings, ExternalId milestoneId, CancellationToken cancellationToken)
    {
        _calls.Add((settings, milestoneId));
        if (Failure is { } error)
        {
            return ValueTask.FromResult<Result<LinearMilestoneView?>>(error);
        }

        return ValueTask.FromResult(Results.Success(_milestones.TryGetValue(milestoneId, out var found) ? found : null));
    }
}
