using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>
/// A prune that runs beside a 'git worktree add' (git's own maintenance starts one after a fetch) can delete the folder under '.git/worktrees' that the add is just making (issue 6852). A stand-in git
/// fails the add the way git does then: the branch is made, the folder is not.
/// </summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class WorktreeAddPrunedTests : IAsyncLifetime
{
    // Each was seen with a real git beside a loop of 'git worktree prune': '.git/worktrees' itself went while it was empty, or the add's folder in it went before 'locked' was written, or before 'gitdir' was, or after both.
    private const string NoParent = "fatal: could not create directory of '.git/worktrees/feat-x': No such file or directory";
    private const string BeforeLocked = "fatal: could not open '.git/worktrees/feat-x/locked' for writing: No such file or directory";
    private const string BeforeGitDir = "fatal: could not open '.git/worktrees/feat-x/gitdir' for writing: No such file or directory";
    private const string AfterBoth = "fatal: not a git repository: /repo/.git/worktrees/feat-x";

    private readonly TempHome _temp = new();
    private TempGitRepo _repo = null!;
    private string _head = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Log => Path.Combine(_temp.Path, "git.log");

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

    [Theory]
    [InlineData(NoParent)]
    [InlineData(BeforeLocked)]
    [InlineData(BeforeGitDir)]
    [InlineData(AfterBoth)]
    public async Task An_add_that_a_prune_broke_is_tried_once_more_with_a_new_branch(string message)
    {
        var made = await Create(message, failures: 1);

        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : null);
        Assert.Equal(_head, await TempGitRepo.GitOut(made.Value.Path, "rev-parse", "HEAD"));
        Assert.Equal("feat/x", await TempGitRepo.GitOut(made.Value.Path, "branch", "--show-current"));
        Assert.Equal(2, await Adds());
    }

    [Fact]
    public async Task An_add_that_a_prune_broke_is_tried_once_more_with_a_branch_that_was_there()
    {
        _ = await _repo.Git("branch", "feat/x");

        var made = await Create(BeforeLocked, failures: 1);

        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : null);
        Assert.Equal(2, await Adds());
    }

    [Fact]
    public async Task An_add_that_a_prune_broke_twice_fails_with_gits_message()
    {
        var made = await Create(BeforeLocked, failures: 2);

        Assert.True(made.IsError);
        Assert.Equal(SindriErrors.WorktreeGitFailed.Code, made.Error.Code);
        Assert.Contains(BeforeLocked, made.Error.Message, StringComparison.Ordinal);
        Assert.Equal(2, await Adds());
    }

    [Theory]
    [InlineData("fatal: could not create leading directories of '/x/.git': Permission denied")]
    [InlineData("fatal: could not create directory of '.git/worktrees/feat-x': Permission denied")]
    [InlineData("fatal: could not open '.git/worktrees/feat-x/locked' for writing: No space left on device")]
    [InlineData("fatal: could not create leading directories of '/repo/.claude/worktrees/feat-x/.git': No such file or directory")]
    [InlineData("fatal: not a git repository: /somewhere/else")]
    public async Task Another_failure_of_the_add_is_not_tried_again(string message)
    {
        var made = await Create(message, failures: 1);

        Assert.True(made.IsError);
        Assert.Equal(SindriErrors.WorktreeGitFailed.Code, made.Error.Code);
        Assert.Contains(message, made.Error.Message, StringComparison.Ordinal);
        Assert.Equal(1, await Adds());
    }

    private async Task<Result<WorktreeCheckout>> Create(string message, int failures) =>
        await new GitWorktrees(git: StandIn(message, failures)).Create(new WorktreeRequest(_repo.Path, _head, "feat/x", Path.Combine(_temp.Path, "feat-x")), Token);

    private async Task<int> Adds() => (await File.ReadAllLinesAsync(Log, Token)).Length;

    // The first adds make the branch, as git does before it makes the folder, print the message and exit 128; the later ones are the real git's.
    private string StandIn(string message, int failures)
    {
        var said = Path.Combine(_temp.Path, "message");
        File.WriteAllText(said, message + "\n");
        string[] lines =
        [
            $"printf '%s\\n' \"$*\" >> '{Log}'",
            $"[ \"$(wc -l < '{Log}')\" -gt {failures.ToString(System.Globalization.CultureInfo.InvariantCulture)} ] && exec git \"$@\"",
            $"git -C '{_repo.Path}' branch feat/x {_head} 2>/dev/null",   // there already when the test made it, or on the second add
            $"cat '{said}' >&2",
            "exit 128",
            string.Empty,
        ];
        return ExecutableScript.Write(Path.Combine(_temp.Path, "git"), string.Join('\n', lines));
    }
}
