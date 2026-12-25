using Aw.Kernel;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Testing;

/// <summary>The synced repos: acme/api.</summary>
public sealed class FakeReviewRepos : IReviewRepos
{
    private static readonly string[] _synced = ["acme/api"];

    /// <inheritdoc />
    public ValueTask<Result<IReadOnlyList<string>>> Synced(CancellationToken cancellationToken) => ValueTask.FromResult<Result<IReadOnlyList<string>>>(_synced);
}
