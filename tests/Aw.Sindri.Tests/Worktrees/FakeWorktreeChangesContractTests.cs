using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Testing.Worktrees;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>The in-memory fake against the worktree-changes contract.</summary>
[Lane(TestLane.Unit)]
public sealed class FakeWorktreeChangesContractTests : WorktreeChangesContract
{
    protected override ValueTask<WorktreeChangesFixture> Create()
    {
        const string tree = "/w/tree";
        var fake = new FakeWorktreeChanges().With(tree, "s0");
        var files = new List<string>();
        var stamp = 0;
        return ValueTask.FromResult(new WorktreeChangesFixture(fake, tree, new string('a', 40), "/w/none",
            added =>
            {
                files.AddRange(added);
                _ = fake.With(tree, Stamp(stamp), [.. files.Order(StringComparer.Ordinal)]);
                return Task.CompletedTask;
            },
            () =>
            {
                _ = fake.With(tree, Stamp(++stamp), [.. files]);
                return Task.CompletedTask;
            }));
    }

    private static string Stamp(int n) => string.Create(CultureInfo.InvariantCulture, $"s{n}");
}
