using Aw.Meta.Core.Commands;
using Aw.Meta.Core.Config;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Gate;
using Aw.Meta.Features.CheckMerge;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.CheckMerge;

/// <summary>merge-check under gate.checks "all" with no approval (#5832): the checks, head, merge state and reviews are read again.</summary>
public sealed class CiAllChecksMergeTests
{
    private const string Pass = """{"name":"build","state":"SUCCESS","bucket":"pass"}""";
    private readonly MetaWorld _world = new();

    private CheckMergeService Service() => new(new MergeReadiness(_world.Config, _world.Gates, _world.Repo, _world.LogFiles, _world.Messages, new LaneAddress(_world.LaneFiles, _world.LaneSessions, _world.Sessions)));

    private async Task Team()
    {
        await _world.Ready();
        var team = (await _world.Config.Load(CancellationToken.None)).Value;
        _ = await _world.Config.Save(team with { Gate = GateConfig.Empty with { Mode = "ci", Checks = "all", RequireApproval = false } }, CancellationToken.None);
        GateStep[] steps = [new("build", GateVerdict.Pass, "SUCCESS"), new("review", GateVerdict.Pass, "none")];
        _ = await _world.Gates.Save(new GateRecord(190, "headsha", string.Empty, ["ci"], steps, GateVerdict.Pass, A.At(5)), CancellationToken.None);
    }

    private void Script(string checks = "[" + Pass + "]", string head = "headsha", string merge = "CLEAN", string review = "", bool draft = false, int checksExit = 0) =>
        _ = _world.Runner
            .When("gh pr view 190 --json headRefOid,baseRefName,reviewDecision,mergeStateStatus", $$"""{"headRefOid":"{{head}}","baseRefName":"main","reviewDecision":"{{review}}","mergeStateStatus":"{{merge}}","reviews":[]}""")
            .When("gh pr view 190 --json headRefOid,isDraft,title,state", $$"""{"headRefOid":"headsha","isDraft":{{(draft ? "true" : "false")}},"title":"Add x","state":"OPEN"}""")
            .When("gh pr checks 190 --json name,state,bucket", _ => new CommandResult(checksExit, checksExit == 0 ? checks : string.Empty, checksExit == 0 ? string.Empty : "boom", TimedOut: false))
            .When("actions/runs?head_sha=", """{"total_count":0,"workflow_runs":[]}""")
            .When("rev-parse --verify --quiet origin/main", "newmain\n")
            .When("git fetch");

    private async Task<string[]> Failed()
    {
        var result = await Service().Handle(new CheckMergeRequest(190), CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        Assert.Equal(result.Value.Ready, result.Value.Checks.All(c => c.Ok));
        return [.. result.Value.Checks.Where(c => !c.Ok).Select(c => c.Name)];
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_green_record_with_every_check_still_green_is_ready()
    {
        await Team();
        Script();

        Assert.Empty(await Failed());
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("[]", 0)]
    [InlineData("""[{"name":"build","state":"SUCCESS","bucket":"pass"},{"name":"late","state":"QUEUED","bucket":"pending"}]""", 0)]
    [InlineData("""[{"name":"build","state":"FAILURE","bucket":"fail"}]""", 0)]
    [InlineData("", 4)]
    public async Task A_check_that_changed_or_could_not_be_read_since_the_record_refuses(string checks, int exit)
    {
        await Team();
        Script(checks, checksExit: exit);

        Assert.Equal(["checks"], await Failed());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_head_that_moved_between_the_two_live_reads_refuses()
    {
        await Team();
        Script(head: "head2");

        Assert.Equal(["checks"], await Failed());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Requested_changes_refuse_at_merge_time()
    {
        await Team();
        Script(review: "CHANGES_REQUESTED");

        Assert.Equal(["review-decision"], await Failed());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_draft_refuses()
    {
        await Team();
        Script(draft: true);

        Assert.Equal(["draft"], await Failed());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_unclean_merge_state_refuses()
    {
        await Team();
        Script(merge: "UNSTABLE");

        Assert.Equal(["merge-state"], await Failed());
    }
}
