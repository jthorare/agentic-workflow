using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Infrastructure.Worktrees;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Worktrees;

/// <summary>The two places that make a detached worktree themselves, a launch without a branch and a scratch checkout, when a prune beside the add deletes the folder it is making (issue 6881).</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class DetachedAddPrunedTests : IAsyncLifetime
{
    private const string Launch = "launch";
    private const string Scratch = "scratch";
    private const string BeforeLocked = "fatal: could not open '.git/worktrees/tree/locked' for writing: No such file or directory";
    private const string AfterBoth = "fatal: not a git repository: /repo/.git/worktrees/tree";
    private const string NoSpace = "fatal: could not open '.git/worktrees/tree/locked' for writing: No space left on device";

    private readonly TempHome _temp = new();
    private TempGitRepo _repo = null!;
    private string _head = null!;
    private AddFailingGit _git = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Tree => Path.Combine(_temp.Path, "tree");

    public async ValueTask InitializeAsync()
    {
        _repo = await TempGitRepo.Create();
        _head = await _repo.Git("rev-parse", "HEAD");
        _ = Directory.CreateDirectory(_temp.Path);
        _git = new AddFailingGit(_temp.Path);
    }

    public ValueTask DisposeAsync()
    {
        _repo.Dispose();
        _temp.Dispose();
        return ValueTask.CompletedTask;
    }

    [Theory]
    [InlineData(Launch, BeforeLocked)]
    [InlineData(Launch, AfterBoth)]
    [InlineData(Scratch, BeforeLocked)]
    [InlineData(Scratch, AfterBoth)]
    public async Task An_add_that_a_prune_broke_is_tried_once_more(string place, string message)
    {
        var error = await Make(place, message, failures: 1);

        Assert.True(error is null, error?.Message);
        Assert.Equal(_head, await TempGitRepo.GitOut(Tree, "rev-parse", "HEAD"));
        Assert.Equal(2, await _git.Adds());
    }

    [Theory]
    [InlineData(Launch)]
    [InlineData(Scratch)]
    public async Task An_add_that_a_prune_broke_twice_fails(string place)
    {
        var error = await Make(place, BeforeLocked, failures: 2);

        Assert.Equal(SindriErrors.LaunchRepoMissing.Code, error?.Code);
        Assert.Equal(2, await _git.Adds());
    }

    [Theory]
    [InlineData(Launch)]
    [InlineData(Scratch)]
    public async Task Another_failure_of_the_add_is_not_tried_again(string place)
    {
        var error = await Make(place, NoSpace, failures: 1);

        Assert.Equal(SindriErrors.LaunchRepoMissing.Code, error?.Code);
        Assert.Equal(1, await _git.Adds());
    }

    [Fact]
    public async Task A_cancelled_add_ends_gits_children_too()
    {
        var pid = Path.Combine(_temp.Path, "pid");
        var git = ExecutableScript.Write(Path.Combine(_temp.Path, "git"), $"sleep 60 &\necho $! > '{pid}.new'\nmv '{pid}.new' '{pid}'\nwait\n");   // the child stands for the 'git reset' that an add checks out with
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var add = WorktreeAdd.Detached(git, _repo.Path, Tree, _head, caller.Token);
        while (!File.Exists(pid))
        {
            await Task.Delay(5, Token);
        }

        await caller.CancelAsync();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => add);

        var child = int.Parse(await File.ReadAllTextAsync(pid, Token), System.Globalization.CultureInfo.InvariantCulture);
        for (var tries = 0; tries < 200 && Lives(child); tries++)   // the kill is sent; the box takes a moment to clear the process away
        {
            await Task.Delay(10, Token);
        }

        Assert.False(Lives(child), "git's child went on after the cancel");
    }

    private static bool Lives(int process)
    {
        try
        {
            using var found = System.Diagnostics.Process.GetProcessById(process);
            return !found.HasExited;
        }
        catch (ArgumentException)
        {
            return false;   // no such process
        }
    }

    private async Task<Error?> Make(string place, string message, int failures)
    {
        var git = _git.Write(message, failures);
        if (place == Launch)
        {
            var step = A.LaunchRequest().Unattended(new StepArgs(Model: null, Policy: null, new StepRef("run", "agent"))).Build() with { RepoPath = _repo.Path, Worktree = Tree };   // no node and nobody at it: the launch that gets no branch
            return await LaunchWorktree.Ensure(LaunchWorktrees.Git(), step, Token, git: git);
        }

        var made = await new GitScratchCheckouts(git).Create(_repo.Path, Tree, _head, Token);
        return made.IsError ? made.Error : null;
    }
}
