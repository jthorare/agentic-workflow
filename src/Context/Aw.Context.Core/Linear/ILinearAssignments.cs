using Aw.Context.Core.Sources;
using Aw.Kernel;

namespace Aw.Context.Core.Linear;

/// <summary>A live, read-only look at the open issues assigned to whoever the profile's Linear key belongs to, across every team and project.</summary>
public interface ILinearAssignments
{
    /// <summary>Reads every page. The answer is complete or it is an error: a failed, partial or oversized read never comes back as a shorter list.</summary>
    /// <param name="settings">The checked 'context.sources.linear' settings.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Who the key belongs to and their open issues, or the error.</returns>
    public ValueTask<Result<LinearAssignmentSet>> Open(LinearSettings settings, CancellationToken cancellationToken);
}
