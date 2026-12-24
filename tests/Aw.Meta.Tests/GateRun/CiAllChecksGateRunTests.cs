using Aw.Meta.Core.Commands;
using Aw.Meta.Core.Config;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Gate;
using Aw.Meta.Features.GateRun;
using Aw.Meta.Testing;
using Aw.Meta.Tests.Reserve;

namespace Aw.Meta.Tests.GateRun;

/// <summary>gate.checks "all" and gate.requireApproval false: a ci gate for a repo with no branch protection (#5832).</summary>
public sealed class CiAllChecksGateRunTests
{
    private const string View = "gh pr view 190 --json headRefOid,baseRefName,reviewDecision,mergeStateStatus";
    private const string Checks = "gh pr checks 190 --json name,state,bucket";
    private const string Runs = "gh api repos/{owner}/{repo}/actions/runs?head_sha=headsha&per_page=100";
    private const string Pass = """{"name":"build","state":"SUCCESS","bucket":"pass"}""";
    private const string Done = """{"total_count":1,"workflow_runs":[{"name":"CI","event":"pull_request","workflow_id":1,"run_number":7,"status":"completed","conclusion":"success","head_sha":"headsha"}]}""";
    private readonly MetaWorld _world = new();

    private GateRunService Service() => new(
        _world.Config,
        new GateWorkspace(_world.Repo, _world.Trees, _world.Paths, _world.LogFiles),
        new GateStepRunner(_world.Runner, _world.Paths),
        _world.Gates,
        Worlds.Reservation(_world),
        _world.Clock,
        _world.Repo);

    private async Task Team(string checks = "all", bool requireApproval = false)
    {
        await _world.Ready();
        var team = (await _world.Config.Load(CancellationToken.None)).Value;
        _ = await _world.Config.Save(team with { Gate = GateConfig.Empty with { Mode = "ci", Checks = checks, RequireApproval = requireApproval } }, CancellationToken.None);
    }

    private static string State(string head = "headsha", string review = "", string merge = "CLEAN", string reviews = "[]") =>
        $$"""{"headRefOid":"{{head}}","baseRefName":"main","reviewDecision":"{{review}}","mergeStateStatus":"{{merge}}","reviews":{{reviews}}}""";

    private void Script(string checks, string? view = null, string runs = Done, int checksExit = 0, string checksError = "", int runsExit = 0) =>
        _ = _world.Runner
            .When(View, view ?? State())
            .When(Checks, _ => new CommandResult(checksExit, checks, checksError, TimedOut: false))
            .When(Runs, runs, runsExit);

    private async Task<GateRecord> Run()
    {
        var result = await Service().Handle(new GateRunRequest(190, []), CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        return result.Value.Gate;
    }

    private static string[] Failed(GateRecord gate) => [.. gate.Steps.Where(s => s.Verdict != GateVerdict.Pass).Select(s => s.Name)];

    [Fact, Trait("Lane", "unit")]
    public async Task Every_check_green_clean_and_no_review_passes_without_an_approval()
    {
        await Team();
        Script($"[{Pass}]");

        var gate = await Run();

        Assert.Equal((GateVerdict.Pass, "headsha"), (gate.Verdict, gate.Head));
        Assert.Equal(["build", "review", "merge-state"], gate.Steps.Select(s => s.Name), StringComparer.Ordinal);
        Assert.DoesNotContain(_world.Runner.Lines, l => l.Contains("--required", StringComparison.Ordinal));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("""{"name":"types","state":"IN_PROGRESS","bucket":"pending"}""")]
    [InlineData("""{"name":"types","state":"FAILURE","bucket":"fail"}""")]
    [InlineData("""{"name":"types","state":"CANCELLED","bucket":"cancel"}""")]
    public async Task A_check_that_is_pending_failed_or_cancelled_fails_the_gate(string other)
    {
        await Team();
        Script($"[{Pass},{other}]");

        var gate = await Run();

        Assert.Equal(GateVerdict.Fail, gate.Verdict);
        Assert.Equal(["types"], Failed(gate));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("[]", 0, "")]
    [InlineData("", 1, "no checks reported on the 'x' branch")]
    [InlineData("""[{"name":"build","state":"SKIPPED","bucket":"skipping"}]""", 0, "")]
    public async Task No_passing_check_fails_the_gate(string checks, int exit, string error)
    {
        await Team();
        Script(checks, checksExit: exit, checksError: error);

        var gate = await Run();

        Assert.Equal(GateVerdict.Fail, gate.Verdict);
        Assert.Equal(["checks"], Failed(gate));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("queued", "")]
    [InlineData("in_progress", "")]
    [InlineData("completed", "failure")]
    [InlineData("completed", "cancelled")]
    [InlineData("completed", "startup_failure")]
    public async Task A_workflow_run_that_is_not_finished_and_green_fails_the_gate_though_every_check_so_far_passed(string status, string conclusion)
    {
        await Team();
        Script($"[{Pass}]", runs: $$"""{"total_count":1,"workflow_runs":[{"name":"CI","event":"pull_request","workflow_id":1,"run_number":7,"status":"{{status}}","conclusion":"{{conclusion}}"}]}""");

        var gate = await Run();

        Assert.Equal(GateVerdict.Fail, gate.Verdict);
        Assert.Equal(["workflow CI"], Failed(gate));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_cancelled_run_that_a_newer_run_of_the_same_workflow_replaced_is_ignored()
    {
        await Team();
        Script($"[{Pass}]", runs: """{"total_count":2,"workflow_runs":[{"name":"CI","event":"pull_request","workflow_id":1,"run_number":8,"status":"completed","conclusion":"success"},{"name":"CI","event":"pull_request","workflow_id":1,"run_number":7,"status":"completed","conclusion":"cancelled"}]}""");

        var gate = await Run();

        Assert.Equal(GateVerdict.Pass, gate.Verdict);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("BEHIND")]
    [InlineData("BLOCKED")]
    [InlineData("UNSTABLE")]
    [InlineData("DIRTY")]
    [InlineData("DRAFT")]
    [InlineData("UNKNOWN")]
    public async Task A_merge_state_that_is_not_clean_fails_the_gate(string state)
    {
        await Team();
        Script($"[{Pass}]", view: State(merge: state));

        var gate = await Run();

        Assert.Equal(["merge-state"], Failed(gate));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("CHANGES_REQUESTED", "[]")]
    [InlineData("", """[{"author":{"login":"a"},"state":"CHANGES_REQUESTED","submittedAt":"2026-01-01T00:00:00Z"},{"author":{"login":"a"},"state":"COMMENTED","submittedAt":"2026-01-02T00:00:00Z"}]""")]
    public async Task Requested_changes_refuse_even_when_no_approval_is_needed(string decision, string reviews)
    {
        await Team();
        Script($"[{Pass}]", view: State(review: decision, reviews: reviews));

        var gate = await Run();

        Assert.Equal(["review"], Failed(gate));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("APPROVED")]
    [InlineData("DISMISSED")]
    public async Task Requested_changes_the_same_reviewer_later_resolved_do_not_refuse(string later)
    {
        await Team();
        Script($"[{Pass}]", view: State(reviews: $$"""[{"author":{"login":"a"},"state":"CHANGES_REQUESTED","submittedAt":"2026-01-01T00:00:00Z"},{"author":{"login":"a"},"state":"{{later}}","submittedAt":"2026-01-02T00:00:00Z"}]"""));

        var gate = await Run();

        Assert.Equal(GateVerdict.Pass, gate.Verdict);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_head_that_moves_while_the_checks_are_read_fails_the_gate()
    {
        await Team();
        var reads = 0;
        _ = _world.Runner
            .When(View, _ => new CommandResult(0, State(head: reads++ == 0 ? "headsha" : "head2"), string.Empty, TimedOut: false))
            .When(Checks, $"[{Pass}]")
            .When(Runs, Done);

        var gate = await Run();

        Assert.Equal(("headsha", GateVerdict.Fail), (gate.Head, gate.Verdict));
        Assert.Equal(["head"], Failed(gate));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("checks")]
    [InlineData("runs")]
    [InlineData("truncated")]
    [InlineData("reviews")]
    public async Task A_failed_or_partial_read_records_nothing(string broken)
    {
        await Team();
        Script(
            broken == "checks" ? string.Empty : $"[{Pass}]",
            view: broken == "reviews" ? """{"headRefOid":"headsha","baseRefName":"main","reviewDecision":"","mergeStateStatus":"CLEAN"}""" : null,
            runs: broken == "truncated" ? """{"total_count":101,"workflow_runs":[]}""" : broken == "runs" ? string.Empty : Done,
            checksExit: broken == "checks" ? 4 : 0,
            runsExit: broken == "runs" ? 1 : 0);

        var result = await Service().Handle(new GateRunRequest(190, []), CancellationToken.None);

        Assert.True(result.IsError);
        Assert.Null((await _world.Gates.Latest(190, CancellationToken.None)).Value);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task All_checks_still_need_an_approval_by_default()
    {
        await Team(requireApproval: true);
        Script($"[{Pass}]");

        var gate = await Run();

        Assert.Equal(["review"], Failed(gate));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task No_approval_alone_still_reads_only_the_required_checks()
    {
        await Team(checks: "required");
        _ = _world.Runner.When(View, State()).When("gh pr checks 190 --required --json name,state,bucket", $"[{Pass}]");

        var gate = await Run();

        Assert.Equal(GateVerdict.Pass, gate.Verdict);
        Assert.DoesNotContain(_world.Runner.Lines, l => l.Contains("actions/runs", StringComparison.Ordinal));
    }
}
