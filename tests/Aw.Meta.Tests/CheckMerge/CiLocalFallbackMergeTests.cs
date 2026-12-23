using Aw.Meta.Core.Commands;
using Aw.Meta.Core.Config;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Gate;
using Aw.Meta.Features.CheckMerge;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.CheckMerge;

/// <summary>gate.localFallback: a local gate run stands in while GitHub has no finished verdict at the head (issue 5936).</summary>
public sealed class CiLocalFallbackMergeTests
{
    private const string Refusal = """[{"message":"The job was not started because recent account payments have failed or your spending limit needs to be increased."}]""";
    private const string Pending = """[{"name":"build","state":"QUEUED","bucket":"pending"}]""";
    private const string Failed = """[{"name":"build","state":"FAILURE","bucket":"fail","link":"https://github.test/o/r/actions/runs/7/job/91234567890"}]""";
    private const string TwoBuilds = """[{"name":"build","state":"FAILURE","bucket":"fail","link":"https://github.test/o/r/actions/runs/7/job/91234567890"},{"name":"build","state":"FAILURE","bucket":"fail","link":"https://github.test/o/r/actions/runs/8/job/91234567891"}]""";
    private const string NoRuns = """{"total_count":0,"workflow_runs":[]}""";
    private readonly MetaWorld _world = new();

    private CheckMergeService Service() => new(new MergeReadiness(_world.Config, _world.Gates, _world.Repo, _world.LogFiles, _world.Messages, new LaneAddress(_world.LaneFiles, _world.LaneSessions, _world.Sessions)));

    private async Task Team(bool fallback = true, string checks = "all")
    {
        await _world.Ready();
        var team = (await _world.Config.Load(CancellationToken.None)).Value;
        _ = await _world.Config.Save(team with { Gate = GateConfig.Empty with { Mode = "ci", Checks = checks, LocalFallback = fallback } }, CancellationToken.None);
    }

    private async Task Local(string head = "headsha", string main = "newmain", GateVerdict verdict = GateVerdict.Pass) =>
        _ = await _world.Gates.Save(new GateRecord(190, head, main, ["repo"], [new GateStep("build", verdict, "log")], verdict, A.At(5)) { Stack = [] }, CancellationToken.None);

    private void Script(string checks, string merge = "UNSTABLE", string annotations = "[]", string baseBranch = "main", string runs = NoRuns) =>
        _ = _world.Runner
            .When("gh pr view 190 --json headRefOid,baseRefName,reviewDecision,mergeStateStatus", $$"""{"headRefOid":"headsha","baseRefName":"{{baseBranch}}","reviewDecision":"APPROVED","mergeStateStatus":"{{merge}}"}""")
            .When("gh pr checks 190 --json name,state,bucket", checks, checks.Length == 0 ? 1 : 0)
            .When("gh api repos/{owner}/{repo}/actions/runs?head_sha=headsha&per_page=100", runs)
            .When("gh api repos/{owner}/{repo}/commits/headsha/check-runs?per_page=100", """{"total_count":1,"check_runs":[{"id":91234567890,"name":"build","conclusion":"failure"}]}""")
            .When("gh api repos/{owner}/{repo}/check-runs/91234567890/annotations", annotations)
            .When("gh pr view 190 --json headRefOid,isDraft,title,state", """{"headRefOid":"headsha","isDraft":false,"title":"Add x","state":"OPEN"}""")
            .When("rev-parse --verify --quiet origin/main", "newmain\n")
            .When("diff --name-only", "src/a.cs\n")
            .When("git fetch");

    private async Task<CheckMergeResponse> Check()
    {
        var result = await Service().Handle(new CheckMergeRequest(190), CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        return result.Value;
    }

    private static string Why(CheckMergeResponse response) => string.Join("; ", response.Checks.Where(c => !c.Ok).Select(c => c.Name + ": " + c.Detail));

    [Theory, Trait("Lane", "unit")]
    [InlineData(Pending, "[]")]
    [InlineData("""[{"name":"CI result (skipped: draft)","state":"SKIPPED","bucket":"skipping"},{"name":"lint","state":"SUCCESS","bucket":"pass"}]""", "[]")]
    [InlineData(Failed, Refusal)]
    [InlineData("[]", "[]")]
    public async Task A_local_pass_at_the_head_and_main_is_ready_while_ci_has_no_verdict(string checks, string annotations)
    {
        await Team();
        await Local();
        Script(checks, annotations: annotations);

        var response = await Check();

        Assert.True(response.Ready, Why(response));
        Assert.Contains(response.Checks, c => c.Name == "gate" && c.Detail.Contains("local gate run", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_red_check_that_ran_refuses_despite_a_local_pass()
    {
        await Team();
        await Local();
        Script(Failed, annotations: """[{"message":"Process completed with exit code 1."}]""");

        Assert.False((await Check()).Ready);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("oldhead", "newmain", "head")]
    [InlineData("headsha", "oldmain", "main")]
    public async Task A_local_pass_at_another_head_or_base_refuses(string head, string main, string failing)
    {
        await Team();
        await Local(head, main);
        Script(Pending);

        var response = await Check();

        Assert.False(response.Ready);
        Assert.Contains(response.Checks, c => !c.Ok && c.Name == failing);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task With_no_local_run_the_refusal_names_the_command()
    {
        await Team();
        Script(Pending);
        _ = await _world.Gates.Save(new GateRecord(190, "headsha", string.Empty, ["ci"], [new GateStep("build", GateVerdict.Fail, "QUEUED (pending)")], GateVerdict.Fail, A.At(5)), CancellationToken.None);

        var response = await Check();

        Assert.False(response.Ready);
        Assert.Contains("aw-meta gate-run 190 --local", Why(response), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_red_step_whose_test_also_fails_on_main_does_not_block_and_is_named()
    {
        await Team();
        _world.LogFiles.Put("log", "failed Shop.Tests.Cart.Total_rounds (3ms)\n  total: 1\n  failed: 1\n");
        var step = new GateStep("build", GateVerdict.Fail, "log") { Reruns = [new TestVerdict("Total_rounds", FlakeVerdict.Flake)] };
        _ = await _world.Gates.Save(new GateRecord(190, "headsha", "newmain", ["repo"], [step], GateVerdict.Fail, A.At(5)) { Stack = [] }, CancellationToken.None);
        Script(Pending);

        var response = await Check();

        Assert.True(response.Ready, Why(response));
        Assert.Contains(response.Checks, c => c.Name == "gate-result" && c.Detail.Contains("Total_rounds", StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_local_run_with_no_step_proves_nothing()
    {
        await Team();
        _ = await _world.Gates.Save(new GateRecord(190, "headsha", "newmain", [], [], GateVerdict.Pass, A.At(5)) { Stack = [] }, CancellationToken.None);
        Script(Pending);

        var response = await Check();

        Assert.False(response.Ready);
        Assert.Contains("ran no step", Why(response), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_refused_check_does_not_excuse_a_failed_one_of_the_same_name()
    {
        await Team();
        await Local();
        _ = _world.Runner.When("check-runs/91234567891/annotations", """[{"message":"Process completed with exit code 1."}]""")
            .When("gh api repos/{owner}/{repo}/commits/headsha/check-runs?per_page=100", """{"total_count":2,"check_runs":[{"id":91234567890,"name":"build","conclusion":"failure"},{"id":91234567891,"name":"build","conclusion":"failure"}]}""");
        Script(TwoBuilds, annotations: Refusal);

        Assert.False((await Check()).Ready);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("7", "failure", true)]
    [InlineData("9", "startup_failure", false)]
    [InlineData("7", "cancelled", false)]
    public async Task A_refusal_excuses_only_the_run_that_was_refused(string run, string conclusion, bool ready)
    {
        await Team();
        await Local();
        Script(Failed, annotations: Refusal, runs: $$"""{"total_count":1,"workflow_runs":[{"workflow_id":1,"run_number":1,"event":"push","name":"CI","status":"completed","conclusion":"{{conclusion}}","html_url":"https://github.test/o/r/actions/runs/{{run}}"}]}""");

        Assert.Equal(ready, (await Check()).Ready);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_pull_request_onto_another_branch_is_not_proven_by_a_merge_onto_main()
    {
        await Team();
        await Local();
        Script(Pending, baseBranch: "release");

        var response = await Check();

        Assert.False(response.Ready);
        Assert.Contains(response.Checks, c => !c.Ok && c.Name == "base");
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("[]", true)]
    [InlineData(Failed, false)]
    public async Task With_no_required_check_every_check_is_judged(string every, bool ready)
    {
        await Team(checks: "required");
        await Local();
        _ = _world.Runner.When("gh pr checks 190 --required", _ => new CommandResult(1, string.Empty, "no required checks reported on the 'main' branch", TimedOut: false));
        Script(every, annotations: """[{"message":"Process completed with exit code 1."}]""");

        Assert.Equal(ready, (await Check()).Ready);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Without_the_key_a_local_record_does_not_stand_in()
    {
        await Team(fallback: false);
        await Local();
        Script(Pending);

        Assert.False((await Check()).Ready);
    }
}
