using Aw.Kernel.Testing;
using Aw.Sindri.Core.Instructions;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Instructions;

[Lane(TestLane.Unit)]
public sealed class FakeStandingInstructionsContractTests : StandingInstructionsContract
{
    protected override IStandingInstructions Create() => new FakeStandingInstructions();
}
