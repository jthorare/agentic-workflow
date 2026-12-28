using Aw.Sindri.Core.Worktrees;
using Xunit;

namespace Aw.Sindri.Testing.Worktrees;

/// <summary>The contract every <see cref="IWorktreeChanges"/> honours, run against <see cref="FakeWorktreeChanges"/> and 'GitWorktreeChanges'.</summary>
public abstract class WorktreeChangesContract
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>A fresh tree with nothing changed.</summary>
    /// <returns>The fixture.</returns>
    protected abstract ValueTask<WorktreeChangesFixture> Create();

    /// <summary>A tree with no change lists no file.</summary>
    /// <returns>The test task.</returns>
    [Fact]
    public async Task A_tree_with_no_change_lists_no_file()
    {
        var f = await Create();

        var changed = await f.Changes.Changed(f.Path, f.Base, Token);

        Expect.True(changed.IsSuccess);
        Expect.Equal(0, changed.Value.Count);
    }

    /// <summary>The changed files come back sorted with '/' separators, nested ones included.</summary>
    /// <returns>The test task.</returns>
    [Fact]
    public async Task Changed_lists_every_changed_file_sorted()
    {
        var f = await Create();
        await f.Change(["b.tf", "infra/prod/a.tf"]);

        var changed = await f.Changes.Changed(f.Path, f.Base, Token);

        Expect.True(changed.IsSuccess);
        Expect.Sequence(["b.tf", "infra/prod/a.tf"], changed.Value);
    }

    /// <summary>The stamp stays the same while the tree does not move.</summary>
    /// <returns>The test task.</returns>
    [Fact]
    public async Task The_stamp_is_stable_while_the_tree_does_not_move()
    {
        var f = await Create();

        var first = await f.Changes.Fingerprint(f.Path, Token);

        Expect.True(first is not null);
        Expect.Equal(first, await f.Changes.Fingerprint(f.Path, Token));
    }

    /// <summary>The stamp moves when the tree moves on.</summary>
    /// <returns>The test task.</returns>
    [Fact]
    public async Task The_stamp_moves_when_the_tree_moves_on()
    {
        var f = await Create();
        var before = await f.Changes.Fingerprint(f.Path, Token);

        await f.Move();

        Expect.True(!string.Equals(before, await f.Changes.Fingerprint(f.Path, Token), StringComparison.Ordinal));
    }

    /// <summary>A folder that holds no tree has no stamp and its read is an error, never an exception.</summary>
    /// <returns>The test task.</returns>
    [Fact]
    public async Task A_folder_with_no_tree_has_no_stamp_and_its_read_fails()
    {
        var f = await Create();

        Expect.True(await f.Changes.Fingerprint(f.Missing, Token) is null);
        Expect.True((await f.Changes.Changed(f.Missing, f.Base, Token)).IsError);
    }
}
