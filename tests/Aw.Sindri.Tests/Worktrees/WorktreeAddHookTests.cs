using Aw.Kernel.Testing;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>A 'git worktree add' whose git ended while a process of its hook still holds git's stderr: git sends a hook's output there, and the add has no time bound of its own (issue 6881).</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class WorktreeAddHookTests : IAsyncLifetime
{
    private const string PruneBroke = "fatal: could not open '.git/worktrees/tree/locked' for writing: No such file or directory";

    private readonly TempHome _temp = new();
    private TempGitRepo _repo = null!;
    private string _head = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Tree => Path.Combine(_temp.Path, "tree");

    /// <summary>The file that the process left behind writes when it ends.</summary>
    private string Ended => Path.Combine(_temp.Path, "ended");

    private string LeaveProcess => $"(sleep 20; : > '{Ended}') &";

    public async ValueTask InitializeAsync()
    {
        _repo = await TempGitRepo.Create();
        _head = await _repo.Git("rev-parse", "HEAD");
        _ = Directory.CreateDirectory(_temp.Path);
    }

    public ValueTask DisposeAsync()
    {
        _repo.Dispose();
        _temp.Dispose();
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task A_detached_add_does_not_wait_for_a_process_its_hook_left()
    {
        await HookThatLeavesAProcess();

        var made = await WorktreeAdd.Detached("git", _repo.Path, Tree, _head, Token);

        Assert.False(File.Exists(Ended), "the add waited for the hook's process");
        Assert.Equal(0, made.Exit);
        Assert.Equal(_head, await TempGitRepo.GitOut(Tree, "rev-parse", "HEAD"));
    }

    [Fact]
    public async Task An_add_with_a_branch_does_not_wait_for_a_process_its_hook_left()
    {
        await HookThatLeavesAProcess();

        var made = await new GitWorktrees().Create(new WorktreeRequest(_repo.Path, _head, "feat/x", Tree), Token);

        Assert.False(File.Exists(Ended), "the add waited for the hook's process");
        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : null);
    }

    [Fact]
    public async Task The_message_of_a_failed_add_is_read_while_a_process_holds_its_stderr()
    {
        var git = new AddFailingGit(_temp.Path);

        var made = await WorktreeAdd.Detached(git.Write(PruneBroke, failures: 1, LeaveProcess), _repo.Path, Tree, _head, Token);

        Assert.False(File.Exists(Ended), "the add waited for the process");
        Assert.Equal(0, made.Exit);
        Assert.Equal(2, await git.Adds());   // the second try needs the message of the first
    }

    private async Task HookThatLeavesAProcess()
    {
        var hooks = Directory.CreateDirectory(Path.Combine(_temp.Path, "hooks")).FullName;
        _ = ExecutableScript.Write(Path.Combine(hooks, "post-checkout"), LeaveProcess + "\n");
        _ = await _repo.Git("config", "core.hooksPath", hooks);
    }
}
