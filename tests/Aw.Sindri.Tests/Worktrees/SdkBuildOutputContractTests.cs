using Aw.Kernel.Testing;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Worktrees;

// A real git repo in a folder of its own. No fake of the port exists.
[Lane(TestLane.Integration)]
public sealed class SdkBuildOutputContractTests : BuildOutputContract, IDisposable
{
    private readonly TempHome _tree = new();

    public void Dispose() => _tree.Dispose();

    internal override (IBuildOutput Output, string Path) Create(bool built, bool ignored)
    {
        var made = new ProcessToolRunner().Run("git", ["init", "--quiet", _tree.Path], TimeSpan.FromSeconds(30), cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(made.ExitCode == 0, made.Error);
        File.WriteAllText(Path.Combine(_tree.Path, ".gitignore"), ignored ? "artifacts/\n" : string.Empty);
        if (built)
        {
            _ = Directory.CreateDirectory(Path.Combine(_tree.Path, "artifacts", "obj"));
        }

        return (new SdkBuildOutput(), _tree.Path);
    }
}
