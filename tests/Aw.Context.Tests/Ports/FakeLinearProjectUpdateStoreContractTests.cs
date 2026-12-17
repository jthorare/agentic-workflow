using Aw.Context.Testing.Records;

namespace Aw.Context.Tests.Ports;

[Trait("Lane", "unit")]
public sealed class FakeLinearProjectUpdateStoreContractTests : LinearProjectUpdateStoreContract<FakeLinearProjectUpdateStore>
{
    protected override FakeLinearProjectUpdateStore Create() => new();
}
