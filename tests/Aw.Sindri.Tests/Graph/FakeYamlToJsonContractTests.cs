using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.Graph;

/// <summary>Contract suite against <see cref="FakeYamlToJson"/>.</summary>
[Lane(TestLane.Unit)]
public sealed class FakeYamlToJsonContractTests : YamlToJsonContract
{
    protected override IYamlToJson Create() => new FakeYamlToJson();
}
