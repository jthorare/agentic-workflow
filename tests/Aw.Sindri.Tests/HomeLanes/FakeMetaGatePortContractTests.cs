using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.HomeLanes;

/// <summary>Binds <see cref="FakeMetaGatePort"/> to <see cref="MetaGatePortContract"/>.</summary>
[Lane(TestLane.Unit)]
public sealed class FakeMetaGatePortContractTests : MetaGatePortContract
{
    protected override IMetaGatePort CreateContractPort() => FakeMetaGatePort.Seeded(new Dictionary<string, Func<MetaGateAsk, Result<MetaGateVerdict>>?>(StringComparer.Ordinal)
    {
        ["web"] = static ask => ask.Pr == 99
            ? new MetaGateVerdict(MetaGateOutcome.Failed, "aw-dec16", "pr failed", [new MetaGateCheck("gate", Ok: false, "red")])
            : new MetaGateVerdict(MetaGateOutcome.Passed, "aw-dec16", "pr passed", [new MetaGateCheck("gate", Ok: true, "green")], Sha: ask.Action == MetaGateAction.Merge ? "0123abc" : null),
        ["api"] = null,
    });
}
