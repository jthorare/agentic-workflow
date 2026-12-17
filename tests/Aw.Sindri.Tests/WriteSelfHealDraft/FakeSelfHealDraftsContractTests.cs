using Aw.Kernel.Testing;
using Aw.Sindri.Core.Health;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.WriteSelfHealDraft;

[Lane(TestLane.Unit)]
public sealed class FakeSelfHealDraftsContractTests : SelfHealDraftsContract
{
    private readonly FakeSelfHealDrafts _fake = new();

    protected override ISelfHealDrafts Drafts => _fake;

    protected override string? Read(string name) => _fake.Drafts.GetValueOrDefault(name);
}
