using Aw.Kernel.Testing;
using Aw.Sindri.Core.Reviews.Readiness;
using Aw.Sindri.Testing.Readiness;

namespace Aw.Sindri.Tests.Reviews.Readiness;

[Lane(TestLane.Unit)]
public sealed class FakeProjectProofSourceContractTests : ProjectProofSourceContract
{
    private readonly FakeProjectProofSource _fake = new();

    protected override IProjectProofSource Create() => _fake;

    protected override Task Seed(long repoId, int number, IReadOnlyList<ProofEntry> entries, CancellationToken cancellationToken)
    {
        _fake.Seed(repoId, number, entries);
        return Task.CompletedTask;
    }
}
