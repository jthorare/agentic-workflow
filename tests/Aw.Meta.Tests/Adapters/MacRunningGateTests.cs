using Aw.Kernel;
using Aw.Meta.Core;
using Aw.Meta.Core.Commands;
using Aw.Meta.Core.Config;
using Aw.Meta.Core.Worktrees;
using Aw.Meta.Infrastructure.Files;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.Adapters;

/// <summary>
/// #6487: lsof names a process by its program only, so the macOS scan takes the command line of every process named aw-meta from
/// one ps call. The sweep removes trees, so a ps that fails or does not answer for such a process is "can't tell", never "no gate runs".
/// </summary>
public sealed class MacRunningGateTests
{
    private const string Gate = "/state/meta/gates/7/tree";
    private const int Self = 300;

    // The scanner (300, aw-meta itself), a gate run (500) and a hook call (600) that lsof both names aw-meta, and a shell (700).
    private const string Lsof =
        "p300\nR1\ncaw-meta\nfcwd\nn/\n"
        + "p500\nR1\ncaw-meta\nfcwd\nn/\n"
        + "p600\nR1\ncaw-meta\nfcwd\nn/\n"
        + "p700\nR1\ncbash\nfcwd\nn/\n";

    private const string Ended = "p300\nR1\ncaw-meta\nfcwd\nn/\np700\nR1\ncbash\nfcwd\nn/\n";

    // ps is asked about the scanner too: it always runs, so ps always has an answer and exits 0
    private const string Scanner = "  300 aw-meta worktree-sweep\n";
    private const string Ps = Scanner + "  500 /opt/my tools/aw-meta gate-run 7 repo\n  600 aw-meta inbox-sync\n";

    private static readonly string[] _asked = ["/work"];
    private readonly MetaWorld _world = new();

    private static TeamConfig Team() => new("t", "/work", ["api"], "meta");

    private MacProcessLocations Locations => new(new MacHostReader("/state", _world.Runner, MacToolPaths.Default, _ => 0), Self);

    private static CommandResult Printed(string stdout, int exitCode = 0) => new(exitCode, stdout, string.Empty, TimedOut: false);

    // A repo with the main worktree and the gate tree of the merged pull request 7, over the macOS scan.
    private async Task<Result<IReadOnlyList<WorktreeReport>>> Inspect()
    {
        _ = _world.Runner
            .When("git fetch", string.Empty)
            .When("rev-parse --verify --quiet origin/main", "mainsha\n")
            .When("worktree list --porcelain", "worktree /work\nHEAD aaaaaaa\nbranch refs/heads/main\n\nworktree " + Gate + "\nHEAD bbbbbbb\ndetached\n")
            .When("gh pr list", "[{\"number\":7,\"state\":\"MERGED\",\"headRefName\":\"feat\",\"headRefOid\":\"ccccccc\"}]")
            .When("--not origin/main", "0\n")
            .When("--not --remotes", "0\n")
            .When("status --porcelain", string.Empty)
            .When("rev-parse --show-toplevel", _ => Printed(Gate + "\n"))
            .When("log -1 --format=%ce", "someone@example.com\n");
        var inspector = new WorktreeInspector(_world.Repo, Locations, _world.Paths, _world.Values, _world.WorktreeFiles, _world.BugfixRecords, _world.Clock);
        return await inspector.Inspect(Team(), WorktreeScope.All, fetch: true, onlyPath: null, CancellationToken.None);
    }

    private int Runs(string tool) => _world.Runner.Requests.Count(r => r.Argv[0] == tool);

    [Fact, Trait("Lane", "unit")]
    public async Task On_macOS_a_running_gate_for_a_merged_pull_request_keeps_its_tree()
    {
        _ = _world.Runner.When("lsof", Lsof).When("/bin/ps", Ps);

        var result = await Inspect();

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        var report = Assert.Single(result.Value, w => w.Path == Gate);
        Assert.Equal(WorktreeDecision.Kept, report.Decision);
        Assert.Contains(report.Reasons, r => r.Contains("running", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task On_macOS_the_gate_tree_is_removable_when_the_only_aw_meta_processes_run_something_else()
    {
        _ = _world.Runner.When("lsof", Lsof).When("/bin/ps", Scanner + "  500 aw-meta gate-run 8\n  600 aw-meta inbox-sync\n");

        var result = await Inspect();

        Assert.Equal(WorktreeDecision.Removable, Assert.Single(result.Value, w => w.Path == Gate).Decision);
    }

    // exit 2, exit 1 with nothing (no pid runs, which the scanner's own disproves), a time-out, a cut listing, ps printing while it says it failed, and no ps at all
    [Theory, Trait("Lane", "unit")]
    [InlineData("exit")]
    [InlineData("none")]
    [InlineData("late")]
    [InlineData("cut")]
    [InlineData("message")]
    [InlineData("missing")]
    public async Task On_macOS_a_ps_that_fails_keeps_every_tree(string how)
    {
        _ = _world.Runner.When("lsof", Lsof);
        _ = how switch
        {
            "exit" => _world.Runner.When("/bin/ps", Ps, exitCode: 2),
            "none" => _world.Runner.When("/bin/ps", _ => Printed(string.Empty, exitCode: 1)),
            "late" => _world.Runner.When("/bin/ps", _ => new CommandResult(-1, Ps, string.Empty, TimedOut: true)),
            "cut" => _world.Runner.When("/bin/ps", _ => Printed(Ps) with { StdoutCut = true }),
            "message" => _world.Runner.When("/bin/ps", _ => new CommandResult(1, Ps, "ps: no more memory", TimedOut: false)),
            _ => _world.Runner,
        };

        var result = await Inspect();

        Assert.True(result.IsError, "the scan must fail, so a sweep removes nothing");
        Assert.Equal(MetaErrors.HostUnreadable.Code, result.Error.Code);
        Assert.Contains("unavailable on macOS", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains("ps", result.Error.Message, StringComparison.Ordinal);
    }

    // The process ended between lsof and ps, its pid went to another program, ps could not read its arguments ("(aw-meta)"), the
    // line can't be read, or ps left out the scanner itself: each is a doubt, so the machine is scanned again.
    [Theory, Trait("Lane", "unit")]
    [InlineData("  300 aw-meta worktree-sweep\n  600 aw-meta inbox-sync\n")]
    [InlineData("  300 aw-meta worktree-sweep\n  500 /bin/sleep 100\n  600 aw-meta inbox-sync\n")]
    [InlineData("  300 aw-meta worktree-sweep\n  500 (aw-meta)\n  600 aw-meta inbox-sync\n")]
    [InlineData("  300 aw-meta worktree-sweep\n  500 /opt/aw-meta-old gate-run 7\n  600 aw-meta inbox-sync\n")]
    [InlineData("  300 aw-meta worktree-sweep\n  500\n  600 aw-meta inbox-sync\n")]
    [InlineData("  500 aw-meta gate-run 8\n  600 aw-meta inbox-sync\n")]
    [InlineData("what is this\n")]
    public async Task On_macOS_a_process_ps_does_not_answer_for_is_never_read_as_no_gate(string ps)
    {
        _ = _world.Runner.When("lsof", Lsof).When("/bin/ps", ps);

        var result = await Inspect();

        Assert.True(result.IsError, "three scans in doubt must fail, so a sweep removes nothing");
        Assert.Equal(MetaErrors.HostUnreadable.Code, result.Error.Code);
        Assert.Contains("unavailable on macOS: ps gave no command line for a process that lsof named aw-meta", result.Error.Message, StringComparison.Ordinal);
        Assert.Equal((3, 3), (Runs("/usr/sbin/lsof"), Runs("/bin/ps")));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task On_macOS_a_process_that_ended_between_lsof_and_ps_is_judged_by_the_next_scan()
    {
        var scan = 0;
        _ = _world.Runner.When("lsof", _ => Printed(scan++ == 0 ? Lsof : Ended)).When("/bin/ps", Scanner + "  600 aw-meta inbox-sync\n");

        var result = await Inspect();

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal(WorktreeDecision.Removable, Assert.Single(result.Value, w => w.Path == Gate).Decision);
        Assert.Equal((2, 1), (Runs("/usr/sbin/lsof"), Runs("/bin/ps")));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Ps_runs_once_for_every_process_named_aw_meta_and_the_scanner_with_the_tool_timeout()
    {
        _ = _world.Runner.When("lsof", Lsof).When("/bin/ps", Ps);

        _ = await Locations.Locations(_asked, TestContext.Current.CancellationToken);

        var request = Assert.Single(_world.Runner.Requests, r => r.Argv[0] == "/bin/ps");
        Assert.Equal(["/bin/ps", "-ww", "-o", "pid=,args=", "-p", "500,600,300"], request.Argv);
        Assert.Equal((TimeSpan.FromSeconds(15), MacTools.OutputCharacterCap), (request.Timeout, request.TailCharacters));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_command_line_starts_at_the_program_so_a_space_in_its_folder_does_not_hide_the_gate()
    {
        _ = _world.Runner.When("lsof", Lsof).When("/bin/ps", Ps);

        var scan = await Locations.Locations(_asked, TestContext.Current.CancellationToken);

        Assert.True(scan.IsSuccess, scan.IsError ? scan.Error.Message : string.Empty);
        Assert.Equal("aw-meta gate-run 7 repo", Assert.Single(scan.Value, p => p.Pid == 500).Command);
        Assert.Equal("aw-meta inbox-sync", Assert.Single(scan.Value, p => p.Pid == 600).Command);
        Assert.Equal("aw-meta", Assert.Single(scan.Value, p => p.Pid == Self).Command);
        Assert.Equal("bash", Assert.Single(scan.Value, p => p.Pid == 700).Command);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("  300 aw-meta x\n  500 ./aw-meta merge-run #7\n", "aw-meta merge-run #7")]
    [InlineData("300 aw-meta x\n500 aw-meta\n", "aw-meta")]
    [InlineData("  300 aw-meta x\n  500 /a/aw-meta worktree-keep --tree /b/aw-meta --reason x\n", "aw-meta worktree-keep --tree /b/aw-meta --reason x")]
    public async Task A_command_line_of_ps_is_read_from_the_first_aw_meta_that_ends_a_path(string ps, string command)
    {
        _ = _world.Runner.When("lsof", "p300\nR1\ncaw-meta\nfcwd\nn/\np500\nR1\ncaw-meta\nfcwd\nn/\n").When("/bin/ps", ps);

        var scan = await Locations.Locations(_asked, TestContext.Current.CancellationToken);

        Assert.True(scan.IsSuccess, scan.IsError ? scan.Error.Message : string.Empty);
        Assert.Equal(command, Assert.Single(scan.Value, p => p.Pid == 500).Command);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Without_another_process_named_aw_meta_ps_does_not_run()
    {
        _ = _world.Runner.When("lsof", Ended);

        var scan = await Locations.Locations(_asked, TestContext.Current.CancellationToken);

        Assert.True(scan.IsSuccess, scan.IsError ? scan.Error.Message : string.Empty);
        Assert.Equal(0, Runs("/bin/ps"));
    }
}
