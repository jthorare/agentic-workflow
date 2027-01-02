using Aw.Kernel.Testing;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Worktrees;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>The .NET SDK adapter against the build-output contract, on a real temp repo.</summary>
[Lane(TestLane.Integration)]
public sealed class SdkBuildOutputContractTests : BuildOutputContract
{
    protected override IBuildOutput Output { get; } = new SdkBuildOutput();
}
