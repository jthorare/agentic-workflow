using System.Globalization;
using System.Text.Json;
using Aw.Meta.Core.Config;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Ids;
using Aw.Meta.Core.Messages;
using Aw.Meta.Features.CheckMerge;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.CheckMerge;

// #4773: a hold from the team's qa lane ("qa holds #N" or "HOLD #N") stops the review path like the reviewer's HOLD, in both
// review modes, until the qa lane's "qa passed <head>" or a later "OK #N at <head>" lifts it (#4795: a stale-sha OK does not).
public sealed class QaHoldTests
{
    private const string Head = "0123456789abcdef0123456789abcdef01234567";
    private const string Old = "fedcba9876543210fedcba9876543210fedcba98";

    private readonly MetaWorld _world = new();
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    private int _next;

    private CheckMergeService Service() => new(new MergeReadiness(_world.Config, _world.Gates, _world.Repo, _world.LogFiles, _world.Messages, new LaneAddress(_world.LaneFiles, _world.LaneSessions, _world.Sessions)));

    private async Task Team(string mode = ReviewConfig.CountsMode, bool qa = true)
    {
        var review = """{"lane":"ideas","mode":"MODE"QA}""".Replace("MODE", mode, StringComparison.Ordinal).Replace("QA", qa ? ""","qaLane":"qa" """ : string.Empty, StringComparison.Ordinal);
        var json = """{"team":"t1","repo":"/work","lanes":["meta","api","ui","ideas","qa"],"metaLane":"meta","review":REVIEW}""".Replace("REVIEW", review, StringComparison.Ordinal);
        var team = JsonSerializer.Deserialize<TeamConfig>(json, _json)!;
        _ = await _world.Config.Save(team, CancellationToken.None);
        _ = await _world.Messages.SetRole(new MetaRole(SessionId.From(MetaWorld.MetaSessionId), "t1-meta"), CancellationToken.None);
    }

    private async Task Inbox(string session, string body)
    {
        var id = MessageId.From(string.Create(CultureInfo.InvariantCulture, $"m-{++_next}"));
        var message = new InboxMessage(id, "uds:/run/" + session + ".sock", session, body, A.At(_next), MessageClassifier.Classify(body));
        _ = await _world.Messages.RecordInbound(MetaWorld.Transcript, _next, [message], CancellationToken.None);
    }

    private void Script()
    {
        var view = """{"headRefOid":"HEAD","isDraft":false,"title":"Add x","state":"OPEN"}""".Replace("HEAD", Head, StringComparison.Ordinal);
        _ = _world.Runner
            .When("gh pr view 190 --json headRefOid,isDraft,title,state", view)
            .When("rev-parse --verify --quiet origin/main", "mainsha\n")
            .When("git fetch");
    }

    private static string ReadyBody() => $"ready #190 {Head}\nGate: Aw.Meta.Tests unit 1336 passed, 0 skipped, 0 failed";

    private async Task<CheckMergeResponse> Check()
    {
        var result = await Service().Handle(new CheckMergeRequest(190), CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        return result.Value;
    }

    private static string[] Failed(CheckMergeResponse response) => [.. response.Checks.Where(c => !c.Ok).Select(c => c.Name)];

    private static string Detail(CheckMergeResponse response, string name) => response.Checks.Single(c => c.Name == name).Detail;

    [Theory, Trait("Lane", "unit")]
    [InlineData(ReviewConfig.CountsMode)]
    [InlineData(ReviewConfig.OkMode)]
    public async Task A_qa_hold_refuses_the_review_check(string mode)
    {
        await Team(mode);
        await Inbox("t1-ideas", $"OK #190 at {Head}");
        await Inbox("t1-api", ReadyBody());
        await Inbox("t1-qa", $"ACTION: qa holds #190 at {Head}\nthe picker eats Enter");
        Script();

        var response = await Check();

        Assert.False(response.Ready);
        Assert.Equal(["review"], Failed(response));
        Assert.Contains("t1-qa holds #190", Detail(response, "review"), StringComparison.Ordinal);
        Assert.Contains($"qa holds #190 at {Head}", Detail(response, "review"), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_HOLD_line_from_qa_refuses_too()
    {
        await Team();
        await Inbox("t1-api", ReadyBody());
        await Inbox("t1-qa", "HOLD #190: broken");
        Script();

        Assert.Equal(["review"], Failed(await Check()));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_later_qa_passed_at_the_head_lifts_the_hold()
    {
        await Team();
        await Inbox("t1-api", ReadyBody());
        await Inbox("t1-qa", $"qa holds #190 at {Old}");
        await Inbox("t1-qa", $"qa passed {Head}\n#190 post-merge looks fine");
        Script();

        var response = await Check();

        Assert.True(response.Ready);
        Assert.Equal("review.mode counts: no OK needed, no HOLD from t1-ideas or t1-qa", Detail(response, "review"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_later_OK_from_qa_lifts_the_hold()
    {
        await Team();
        await Inbox("t1-api", ReadyBody());
        await Inbox("t1-qa", $"qa holds #190 at {Old}");
        await Inbox("t1-qa", $"OK #190 at {Head}");
        Script();

        Assert.True((await Check()).Ready);
    }

    // #4795: the qa lane's OK lifts its hold only at the head, like "qa passed".
    [Fact, Trait("Lane", "unit")]
    public async Task A_later_OK_from_qa_at_an_old_sha_keeps_the_hold()
    {
        await Team();
        await Inbox("t1-api", ReadyBody());
        await Inbox("t1-qa", $"qa holds #190 at {Old}");
        await Inbox("t1-qa", $"OK #190 at {Old}");
        Script();

        var response = await Check();

        Assert.False(response.Ready);
        Assert.Equal(["review"], Failed(response));
        Assert.Contains("t1-qa holds #190", Detail(response, "review"), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_OK_from_qa_at_the_head_after_a_stale_OK_lifts_the_hold()
    {
        await Team();
        await Inbox("t1-api", ReadyBody());
        await Inbox("t1-qa", $"qa holds #190 at {Old}");
        await Inbox("t1-qa", $"OK #190 at {Old}");
        await Inbox("t1-qa", $"OK #190 at {Head[..7]}");
        Script();

        Assert.True((await Check()).Ready);
    }

    // #4797: the qa lane's real pass line to meta names the pull request before the sha.
    [Fact, Trait("Lane", "unit")]
    public async Task A_STATUS_qa_passed_for_the_pr_at_the_head_lifts_the_hold()
    {
        await Team();
        await Inbox("t1-api", ReadyBody());
        await Inbox("t1-qa", $"ACTION: qa holds #190 at {Old[..10]}");
        await Inbox("t1-qa", $"STATUS: qa passed #190 at {Head}");
        Script();

        Assert.True((await Check()).Ready);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_qa_passed_for_another_pr_at_the_head_keeps_the_hold()
    {
        await Team();
        await Inbox("t1-api", ReadyBody());
        await Inbox("t1-qa", $"ACTION: qa holds #190 at {Old[..10]}");
        await Inbox("t1-qa", $"STATUS: qa passed #191 at {Head}");
        Script();

        Assert.Equal(["review"], Failed(await Check()));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_qa_passed_at_another_sha_does_not_lift_the_hold()
    {
        await Team();
        await Inbox("t1-api", ReadyBody());
        await Inbox("t1-qa", $"qa holds #190 at {Head}");
        await Inbox("t1-qa", $"qa passed {Old}");
        Script();

        Assert.Equal(["review"], Failed(await Check()));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_qa_passed_before_the_hold_does_not_lift_it()
    {
        await Team();
        await Inbox("t1-api", ReadyBody());
        await Inbox("t1-qa", $"qa passed {Head}");
        await Inbox("t1-qa", $"qa holds #190 at {Head}");
        Script();

        Assert.Equal(["review"], Failed(await Check()));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_hold_from_a_lane_that_is_neither_qa_nor_the_reviewer_changes_nothing()
    {
        await Team();
        await Inbox("t1-api", ReadyBody());
        await Inbox("t1-ui", "HOLD #190: not mine to say");
        await Inbox("t1-ui", "qa holds #190");
        Script();

        Assert.True((await Check()).Ready);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Without_a_qaLane_the_qa_hold_is_ignored()
    {
        await Team(qa: false);
        await Inbox("t1-api", ReadyBody());
        await Inbox("t1-qa", $"ACTION: qa holds #190 at {Head}");
        Script();

        var response = await Check();

        Assert.True(response.Ready);
        Assert.Equal("review.mode counts: no OK needed, no HOLD from t1-ideas", Detail(response, "review"));
    }
}
