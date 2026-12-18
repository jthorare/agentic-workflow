using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;
using Xunit;

namespace Aw.Sindri.Testing.Worktrees;

/// <summary>The contract every <see cref="IWorktreeRegistry"/> honours, run against both <see cref="FakeWorktreeRegistry"/> and 'FileWorktreeRegistry'.</summary>
public abstract class WorktreeRegistryContract
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>A fresh missing registry and hooks to damage and restore it.</summary>
    /// <returns>The registry under test, its path, a damage action, and a restore action.</returns>
    protected abstract (IWorktreeRegistry Registry, string Path, Action Damage, Action Restore) CreateRegistry();

    /// <summary>Sample worktree record for contract assertions.</summary>
    /// <param name="id">Worktree id.</param>
    /// <param name="branch">Branch name.</param>
    /// <returns>A managed worktree record.</returns>
    protected static ManagedWorktree Sample(string id = "wt_0123456789ab", string branch = "feat/x") =>
        new(id, "demo", "/repos/demo", branch, "/wt/demo/feat-x", "human:cli", new string('a', 40), "git_worktree", KnownInstants.Epoch);

    /// <summary>A missing registry reads as unknown to Known, empty to List and ReadForWrite, and persists Add/Remove.</summary>
    /// <returns>The test task.</returns>
    [Fact]
    public async Task Missing_registry_reads_as_unknown_and_accepts_add_and_remove()
    {
        var (registry, _, _, _) = CreateRegistry();
        var item = Sample();

        Expect.True(await registry.Known(Token) is null);
        Expect.Equal(0, (await registry.List(Token)).Count);
        var preflight = await registry.ReadForWrite(Token);
        Expect.True(preflight.IsSuccess);
        Expect.Equal(0, preflight.Value.Count);

        Expect.True((await registry.Add(item, Token)).IsSuccess);
        Expect.Sequence([item], await registry.Known(Token) ?? []);

        Expect.True((await registry.Remove(item, Token)).IsSuccess);
        Expect.Equal(0, (await registry.Known(Token) ?? [item]).Count);
    }

    /// <summary>Remove on a missing registry is a no-op and keeps Known returning null.</summary>
    /// <returns>The test task.</returns>
    [Fact]
    public async Task Remove_on_a_missing_registry_is_a_noop_and_keeps_known_unknown()
    {
        var (registry, _, _, _) = CreateRegistry();

        Expect.True((await registry.Remove(Sample(), Token)).IsSuccess);
        Expect.True(await registry.Known(Token) is null);
    }

    /// <summary>A damaged registry reads as unknown/empty without throwing, refuses ReadForWrite/Add/Remove with SND-WT-009 naming its path, and preserves entries when restored.</summary>
    /// <returns>The test task.</returns>
    [Fact]
    public async Task Damaged_registry_refuses_writes_naming_path_and_preserves_entries_on_restore()
    {
        var (registry, path, damage, restore) = CreateRegistry();
        var kept = Sample();
        Expect.True((await registry.Add(kept, Token)).IsSuccess);

        damage();
        try
        {
            Expect.True(await registry.Known(Token) is null);
            Expect.Equal(0, (await registry.List(Token)).Count);

            var preflight = await registry.ReadForWrite(Token);
            Expect.True(preflight.IsError);
            Expect.Equal(SindriErrors.WorktreeRegistryUnusable.Code, preflight.Error.Code);
            Expect.True(preflight.Error.Message.Contains(path, StringComparison.Ordinal));

            var add = await registry.Add(Sample("wt_fedcba987654", "feat/y"), Token);
            Expect.True(add.IsError);
            Expect.Equal(SindriErrors.WorktreeRegistryUnusable.Code, add.Error.Code);
            Expect.True(add.Error.Message.Contains(path, StringComparison.Ordinal));

            var remove = await registry.Remove(kept, Token);
            Expect.True(remove.IsError);
            Expect.Equal(SindriErrors.WorktreeRegistryUnusable.Code, remove.Error.Code);
            Expect.True(remove.Error.Message.Contains(path, StringComparison.Ordinal));
        }
        finally
        {
            restore();
        }

        Expect.Sequence([kept], await registry.Known(Token) ?? []);
    }
}
