using Aw.Sindri.Client.Adapters;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Infrastructure.Profile;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.Graph;

/// <summary>Contract suite against the live <see cref="YamlToJsonConverter"/>.</summary>
[Lane(TestLane.Unit)]
public sealed class LiveYamlToJsonContractTests : YamlToJsonContract
{
    protected override IYamlToJson Create() => new YamlToJsonConverter();
}
