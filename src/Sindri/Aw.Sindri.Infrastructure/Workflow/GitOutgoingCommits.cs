using Aw.Kernel;
using Aw.Sindri.Core.Checks;

namespace Aw.Sindri.Infrastructure.Workflow;

/// <summary><see cref="IOutgoingCommits"/> through git. Red: it answers that the remote has every commit.</summary>
internal sealed class GitOutgoingCommits : IOutgoingCommits
{
    public ValueTask<Result<IReadOnlyList<OutgoingCommit>>> NotOnRemote(string repo, string sha, string? remoteSha, CancellationToken cancellationToken) =>
        ValueTask.FromResult(Results.Success<IReadOnlyList<OutgoingCommit>>([]));
}
