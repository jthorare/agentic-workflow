using Aw.Kernel.Testing;
using Aw.Sindri.Core.Instructions;
using Aw.Sindri.Infrastructure.Instructions;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Instructions;

[Lane(TestLane.Integration)]
public sealed class FileStandingInstructionsContractTests : StandingInstructionsContract, IDisposable
{
    private readonly string _home = Directory.CreateTempSubdirectory("aw-standing-contract-").FullName;

    public void Dispose() => Directory.Delete(_home, recursive: true);

    protected override IStandingInstructions Create() => new FileStandingInstructions(new FakeSindriHome(_home));
}
