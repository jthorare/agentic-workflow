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
    private const string Failed = """[{"name":"build","state":"FAILURE","bucket":"fail"}]""";
    private readonly MetaWorld _world = new();

    private CheckMergeService Service() => new(new MergeReadiness(_world.Config, _world.Gates, _world.Repo, _world.LogFiles, _world.Messages, new LaneAddress(_world.LaneFiles, _world.LaneSessions, _world.Sessions)));

    private async Task Team(bool fallback = true)
    {
        await _world.Ready();
        var team = (await _world.Config.Load(CancellationToken.None)).Value;
        _ = await _world.Config.Save(team with { Gate = GateConfig.Empty with { Mode = "ci", Checks = "all", LocalFallback = fallback } }, CancellationToken.None);
    }

    private async Task Local(string head = "headsha", string main = "newmain", GateVerdict verdict = GateVerdict.Pass) =>
        _ = await _world.Gates.Save(new GateRecord(190, head, main, ["repo"], [new GateStep("build", verdict, "log")], verdict, A.At(5)) { Stack = [] }, CancellationToken.None);

    private void Script(string checks, string merge = "UNSTABLE", string annotations = "[]") =>
        _ = _world.Runner
            .When("gh pr view 190 --json headRefOid,baseRefName,reviewDecision,mergeStateStatus", $$"""{"headRefOid":"headsha","baseRefName":"main","reviewDecision":"APPROVED","mergeStateStatus":"{{merge}}"}""")
            .When("gh pr checks 190 --json name,state,bucket", checks, checks.Length == 0 ? 1 : 0)
            .When("gh api repos/{owner}/{repo}/actions/runs?head_sha=headsha&per_page=100", """{"total_count":0,"workflow_runs":[]}""")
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
    public async Task Without_the_key_a_local_record_does_not_stand_in()
    {
        await Team(fallback: false);
        await Local();
        Script(Pending);

        Assert.False((await Check()).Ready);
    }
}
