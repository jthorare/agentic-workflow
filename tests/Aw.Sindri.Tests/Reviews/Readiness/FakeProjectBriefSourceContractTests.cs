using Aw.Kernel.Testing;
using Aw.Sindri.Core.Reviews.Readiness;
using Aw.Sindri.Testing.Readiness;

namespace Aw.Sindri.Tests.Reviews.Readiness;

[Lane(TestLane.Unit)]
public sealed class FakeProjectBriefSourceContractTests : ProjectBriefSourceContract
{
    private readonly FakeProjectBriefSource _fake = new();

    protected override IProjectBriefSource Create() => _fake;

    protected override Task Seed(long repoId, int number, ProjectBrief brief, CancellationToken cancellationToken)
    {
        _fake.Seed(repoId, number, brief);
        return Task.CompletedTask;
    }
}
