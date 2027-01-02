using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Worktrees;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>Who works in a worktree on macOS, by what lsof prints (issue 7651). Without an answer somebody may.</summary>
[Lane(TestLane.Unit)]
public sealed class MacWorktreeHoldersTests
{
    [Theory]
    [InlineData("p12\nfcwd\ntDIR\nn/no/such/tree", "process 12")]
    [InlineData("p11\nfcwd\ntDIR\nn/\np12\nfcwd\ntDIR\nn/no/such/tree/src", "process 12")]
    [InlineData("p12\nfcwd\ntDIR\nn/no/such/tree-2", null)]
    [InlineData("p12\nfcwd\ntDIR\nn/no/such", null)]
    [InlineData("p12\nfcwd\ntunknown", "can't read")]
    [InlineData("", "did not answer")]
    [InlineData(null, "did not answer")]
    public void A_process_in_the_tree_or_a_look_that_failed_holds_it(string? output, string? holder)
    {
        var found = new MacWorktreeHolders(new Lsof(output)).In("/no/such/tree", CancellationToken.None);

        if (holder is null)
        {
            Assert.Null(found);
            return;
        }

        Assert.Contains(holder, found, StringComparison.Ordinal);
    }

    private sealed class Lsof(string? output) : IMacTools
    {
        public string? Run(string tool, IReadOnlyList<string> arguments, CancellationToken cancellationToken) => output;
    }
}
