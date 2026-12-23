using Aw.Meta.Core.Commands;
using Aw.Meta.Core.Config;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Gate;
using Aw.Meta.Features.MergeRun;
using Aw.Meta.Testing;
using Aw.Meta.Tests.Reserve;

namespace Aw.Meta.Tests.MergeRun;

/// <summary>merge-run in ci mode reads GitHub itself when it has no passing record at the current head (#5832).</summary>
public sealed class CiMergeRunTests
{
    private const string Pass = """{"name":"build","state":"SUCCESS","bucket":"pass"}""";
    private readonly MetaWorld _world = new();

    private MergeRunService Service() => new(_world.Readiness, _world.Repo, _world.Gates, new MergeRecorder(_world.Repo, _world.Values, _world.Gates, _world.Log, Worlds.Reservation(_world), _world.Clock, _world.Board), new CiGateReader(_world.Config, _world.Repo, _world.Gates, _world.Clock));

    private async Task Team(string check = Pass, string mode = "ci", string merge = "CLEAN")
    {
        await _world.ReadyWithGate();
        var team = (await _world.Config.Load(CancellationToken.None)).Value;
        _ = await _world.Config.Save(team with { Gate = GateConfig.Empty with { Mode = mode, Checks = "all", RequireApproval = false } }, CancellationToken.None);
        _ = _world.Runner
            .When("gh pr view 190 --json headRefOid,baseRefName,reviewDecision,mergeStateStatus", $$"""{"headRefOid":"headsha","baseRefName":"main","reviewDecision":"","mergeStateStatus":"{{merge}}","reviews":[]}""")
            .When("gh pr view 190 --json headRefOid,isDraft,title,state", """{"headRefOid":"headsha","isDraft":false,"title":"Add x","state":"OPEN"}""")
            .When("gh pr checks 190 --json name,state,bucket", $"[{Pass},{check}]")
            .When("actions/runs?head_sha=headsha", """{"total_count":0,"workflow_runs":[]}""")
            .When("gh api graphql", QueueAnswers.Off)
            .When("gh pr merge 190 --merge")
            .When("rev-parse --verify --quiet origin/main", "newmain\n")
            .When("git fetch");
    }

    private async Task Save(string head, GateVerdict verdict)
    {
        GateStep[] steps = [new("build", verdict, "IN_PROGRESS (pending)")];
        _ = await _world.Gates.Save(new GateRecord(190, head, string.Empty, ["ci"], steps, verdict, A.At(5)), CancellationToken.None);
    }

    private async Task<MergeRunResponse> Merge()
    {
        var result = await Service().Handle(new MergeRunRequest(190), CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        return result.Value;
    }

    private bool Merged() => _world.Runner.Lines.Any(l => l.StartsWith("gh pr merge", StringComparison.Ordinal));

    [Theory, Trait("Lane", "unit")]
    [InlineData(null, GateVerdict.Pass)]
    [InlineData("oldhead", GateVerdict.Pass)]
    [InlineData("headsha", GateVerdict.Fail)]
    public async Task No_passing_record_at_the_head_is_read_from_github_and_merges_when_green(string? head, GateVerdict verdict)
    {
        await Team();
        if (head is not null)
        {
            await Save(head, verdict);
        }

        var response = await Merge();

        Assert.True(response.Merged, string.Join("; ", response.Checks.Where(c => !c.Ok).Select(c => c.Name + ": " + c.Detail)));
        var latest = (await _world.Gates.Latest(190, CancellationToken.None)).Value!;
        Assert.Equal(("headsha", GateVerdict.Pass), (latest.Head, latest.Verdict));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("""{"name":"Bash tests","state":"IN_PROGRESS","bucket":"pending"}""", "pending")]
    [InlineData("""{"name":"Bash tests","state":"CANCELLED","bucket":"cancel"}""", "cancelled")]
    [InlineData("""{"name":"Bash tests","state":"FAILURE","bucket":"fail"}""", "failed")]
    [InlineData("""{"name":"Bash tests","state":"cancel","bucket":"cancel"}""", "cancelled")]
    public async Task A_check_that_is_not_green_refuses_and_says_which_check_and_how(string check, string word)
    {
        await Team(check, merge: "UNSTABLE");

        var response = await Merge();

        Assert.False(response.Merged);
        Assert.False(Merged());
        var result = response.Checks.Single(c => c.Name == "gate-result");
        Assert.False(result.Ok);
        Assert.Contains("Bash tests", result.Detail, StringComparison.Ordinal);
        Assert.Contains(word, result.Detail, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Local_mode_with_no_record_still_refuses_and_reads_no_checks()
    {
        await Team(mode: "local");

        var response = await Merge();

        Assert.False(response.Merged);
        Assert.Contains(response.Checks, c => c.Name == "gate" && !c.Ok);
        Assert.DoesNotContain(_world.Runner.Lines, l => l.StartsWith("gh pr checks", StringComparison.Ordinal));
    }
}
