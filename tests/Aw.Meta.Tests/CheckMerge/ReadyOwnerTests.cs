using System.Globalization;
using System.Text.Json;
using Aw.Meta.Core.Config;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Core.Ids;
using Aw.Meta.Core.Messages;
using Aw.Meta.Features.CheckMerge;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.CheckMerge;

// #3854: in review.mode counts the lane that sent a pull request's first ready owns its readies. A later ready for that pull
// request from another sender (a lane that typed the wrong number) does not count, and the ready check says it was ignored.
// A ready with no sender name, and every ready outside counts mode, keep the newest-ready rule. The owner is matched by name or
// by the socket of its first ready (#4607). The first ready owns whether or not meta dismissed it; only a ready marked not-owner
// is dropped (#4608).
public sealed class ReadyOwnerTests
{
    private const string Head = "0123456789abcdef0123456789abcdef01234567";
    private const string Old = "fedcba9876543210fedcba9876543210fedcba98";

    private readonly MetaWorld _world = new();
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    private int _next;

    private CheckMergeService Service() => new(new MergeReadiness(_world.Config, _world.Gates, _world.Repo, _world.LogFiles, _world.Messages, new LaneAddress(_world.LaneFiles, _world.LaneSessions, _world.Sessions)));

    private async Task Team(string mode = ReviewConfig.CountsMode)
    {
        var json = """{"team":"t1","repo":"/work","lanes":["meta","api","ui","ideas"],"metaLane":"meta","review":{"lane":"ideas","mode":"MODE"}}"""
            .Replace("MODE", mode, StringComparison.Ordinal);
        var team = JsonSerializer.Deserialize<TeamConfig>(json, _json)!;
        _ = await _world.Config.Save(team, CancellationToken.None);
        _ = await _world.Messages.SetRole(new MetaRole(SessionId.From(MetaWorld.MetaSessionId), "t1-meta"), CancellationToken.None);
    }

    // One inbound message; an empty name records a sender with no session name.
    private async Task Inbox(string name, string body) => _ = await Sent(name, body);

    // The same, returning the message id so a test can dismiss or defer it.
    // The socket is the sender's name unless a test gives one: a renamed session keeps its socket, and "" records none.
    private async Task<MessageId> Sent(string name, string body, string? socket = null)
    {
        var id = MessageId.From(string.Create(CultureInfo.InvariantCulture, $"m-{++_next}"));
        socket ??= "uds:/run/" + (name.Length == 0 ? "anon" : name) + ".sock";
        var message = new InboxMessage(id, socket, name, body, A.At(_next), MessageClassifier.Classify(body));
        _ = await _world.Messages.RecordInbound(MetaWorld.Transcript, _next, [message], CancellationToken.None);
        return id;
    }

    // What `aw-meta inbox-dismiss <id> --reason ...` and `inbox-defer` store on a message.
    private async Task Dismiss(MessageId id) =>
        _ = await _world.Messages.Resolve(id, new MessageResolution(MessageResolutionKind.Dismissed, "seen; holding for qa"), CancellationToken.None);

    // What `aw-meta inbox-dismiss <id> --not-owner` stores: a dismissal with the not-owner mark.
    private async Task NotOwner(MessageId id) =>
        _ = await _world.Messages.Resolve(id, new MessageResolution(MessageResolutionKind.Dismissed, "wrong PR number") { NotOwner = true }, CancellationToken.None);

    private async Task Defer(MessageId id) =>
        _ = await _world.Messages.Resolve(id, new MessageResolution(MessageResolutionKind.Deferred, "gate running", A.At(1000)), CancellationToken.None);

    private void Script()
    {
        var view = """{"headRefOid":"HEAD","isDraft":false,"title":"Add x","state":"OPEN"}""".Replace("HEAD", Head, StringComparison.Ordinal);
        _ = _world.Runner
            .When("gh pr view 190 --json headRefOid,isDraft,title,state", view)
            .When("rev-parse --verify --quiet origin/main", "mainsha\n")
            .When("git fetch");
    }

    private static string ReadyBody(string sha = Head, string counts = "1336 passed, 0 skipped, 0 failed") =>
        $"ready #190 {sha}\nGate: Aw.Meta.Tests unit {counts}";

    private async Task<CheckMergeResponse> Check()
    {
        var result = await Service().Handle(new CheckMergeRequest(190), CancellationToken.None);
        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : string.Empty);
        return result.Value;
    }

    private static string Detail(CheckMergeResponse response, string name) => response.Checks.Single(c => c.Name == name).Detail;

    [Fact, Trait("Lane", "unit")]
    public async Task A_later_ready_from_another_lane_is_ignored_and_named()
    {
        await Team();
        await Inbox("t1-api", ReadyBody());
        await Inbox("t1-ui", ReadyBody(sha: Old));
        Script();

        var response = await Check();

        Assert.True(response.Ready);
        Assert.Equal(
            $"ready at {Head}; ignored the ready from t1-ui at {Old}: t1-api sent the first ready for #190, so only its readies count",
            Detail(response, "ready"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Another_lanes_ready_at_the_head_does_not_stand_in_for_the_owners()
    {
        await Team();
        await Inbox("t1-api", ReadyBody(sha: Old));
        await Inbox("t1-ui", ReadyBody());
        Script();

        var response = await Check();

        Assert.False(response.Ready);
        Assert.Equal(
            $"the newest ready is at {Old}, the head is {Head}; ignored the ready from t1-ui at {Head}: t1-api sent the first ready for #190, so only its readies count",
            Detail(response, "ready"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Another_lanes_failed_counts_do_not_replace_the_owners()
    {
        await Team();
        await Inbox("t1-api", ReadyBody());
        await Inbox("t1-ui", ReadyBody(counts: "10 passed, 0 skipped, 3 failed"));
        Script();

        var response = await Check();

        Assert.True(response.Ready);
        Assert.Equal("1 count line(s), 0 failed", Detail(response, "counts"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_owners_newest_ready_counts_with_no_ignored_note()
    {
        await Team();
        await Inbox("t1-api", ReadyBody(sha: Old));
        await Inbox("t1-api", ReadyBody());
        Script();

        var response = await Check();

        Assert.True(response.Ready);
        Assert.Equal($"ready at {Head}", Detail(response, "ready"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task An_older_ready_from_another_lane_is_not_named()
    {
        await Team();
        await Inbox("t1-api", ReadyBody(sha: Old));
        await Inbox("t1-ui", ReadyBody(sha: Old));
        await Inbox("t1-api", ReadyBody());
        Script();

        var response = await Check();

        Assert.True(response.Ready);
        Assert.Equal($"ready at {Head}", Detail(response, "ready"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_first_ready_with_no_sender_name_owns_nothing_so_the_newest_counts()
    {
        await Team();
        await Inbox(string.Empty, ReadyBody());
        await Inbox("t1-ui", ReadyBody(sha: Old));
        Script();

        var response = await Check();

        Assert.False(response.Ready);
        Assert.Equal($"the newest ready is at {Old}, the head is {Head}", Detail(response, "ready"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_later_ready_with_no_sender_name_still_counts()
    {
        await Team();
        await Inbox("t1-api", ReadyBody(sha: Old));
        await Inbox(string.Empty, ReadyBody());
        Script();

        var response = await Check();

        Assert.True(response.Ready);
        Assert.Equal($"ready at {Head}", Detail(response, "ready"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Outside_counts_mode_the_newest_ready_counts_whoever_sent_it()
    {
        await Team(ReviewConfig.OkMode);
        await Inbox("t1-ideas", $"OK #190 at {Head}");
        await Inbox("t1-api", ReadyBody());
        await Inbox("t1-ui", ReadyBody(sha: Old));
        Script();

        var response = await Check();

        Assert.False(response.Ready);
        Assert.Equal($"the newest ready is at {Old}, the head is {Head}", Detail(response, "ready"));
    }

    // #4607: a recycled lane sends its next ready under another name (its digest prompt) from the same socket. The socket of the
    // owning ready is the owner too, the same rule as InboxMessage.IsFromLane.
    private const string ApiSocket = "uds:/run/17693.sock";
    private const string DigestName = "Read and continue from /home/dev/.agentic-workflow/digests/t1-api-2026-11-29.md, then carry on with the queue";

    [Fact, Trait("Lane", "unit")]
    public async Task The_owner_under_another_name_on_the_same_socket_still_owns_its_readies()
    {
        await Team();
        _ = await Sent("t1-api", ReadyBody(sha: Old), ApiSocket);
        _ = await Sent(DigestName, ReadyBody(), ApiSocket);
        Script();

        var response = await Check();

        Assert.True(response.Ready);
        Assert.Equal($"ready at {Head}", Detail(response, "ready"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Another_name_on_another_socket_is_ignored_and_a_long_name_is_cut()
    {
        await Team();
        _ = await Sent("t1-api", ReadyBody(), ApiSocket);
        _ = await Sent(DigestName, ReadyBody(sha: Old), "uds:/run/20001.sock");
        Script();

        var response = await Check();

        Assert.True(response.Ready);
        Assert.Equal(
            $"ready at {Head}; ignored the ready from {DigestName[..80]}... at {Old}: t1-api sent the first ready for #190, so only its readies count",
            Detail(response, "ready"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task With_no_socket_recorded_only_the_name_says_who_owns()
    {
        await Team();
        _ = await Sent("t1-api", ReadyBody(sha: Old), string.Empty);
        _ = await Sent("t1-ui", ReadyBody(), string.Empty);
        Script();

        var response = await Check();

        Assert.False(response.Ready);
        Assert.Equal(
            $"the newest ready is at {Old}, the head is {Head}; ignored the ready from t1-ui at {Head}: t1-api sent the first ready for #190, so only its readies count",
            Detail(response, "ready"));
    }

    // #4623 item 4: a name-only first ready (no socket recorded) owns by name alone. A later ready under another name with a
    // socket cannot match it, so it is ignored and named. ReviewProof reads this as intended: nothing links the two senders.
    [Fact, Trait("Lane", "unit")]
    public async Task A_name_only_first_ready_owns_so_a_later_other_name_with_a_socket_is_ignored()
    {
        await Team();
        _ = await Sent("t1-api", ReadyBody(sha: Old), string.Empty);
        _ = await Sent("t1-ui", ReadyBody(), "uds:/run/30001.sock");
        Script();

        var response = await Check();

        Assert.False(response.Ready);
        Assert.Equal(
            $"the newest ready is at {Old}, the head is {Head}; ignored the ready from t1-ui at {Head}: t1-api sent the first ready for #190, so only its readies count",
            Detail(response, "ready"));
    }

    // #4608: the FIRST ready owns, dismissed or not. Meta dismisses readies as routine bookkeeping ("seen; holding for qa"), so a
    // dismissal says nothing about who owns. Only the not-owner mark (`inbox-dismiss --not-owner`) drops a ready: it never owns
    // and is no proof for the pull request.
    [Fact, Trait("Lane", "unit")]
    public async Task A_routinely_dismissed_first_ready_still_owns_so_a_later_stray_does_not_count()
    {
        await Team();
        var first = await Sent("t1-api", ReadyBody(sha: Old));
        await Dismiss(first);
        await Inbox("t1-ui", ReadyBody(sha: Old, counts: "10 passed, 0 skipped, 3 failed"));
        await Inbox("t1-api", ReadyBody());
        Script();

        var response = await Check();

        Assert.True(response.Ready);
        Assert.Equal($"ready at {Head}", Detail(response, "ready"));
        Assert.Equal("1 count line(s), 0 failed", Detail(response, "counts"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_plainly_dismissed_stray_first_ready_still_owns_until_it_is_marked_not_owner()
    {
        await Team();
        var stray = await Sent("t1-ui", ReadyBody(sha: Old));
        await Inbox("t1-api", ReadyBody());
        await Dismiss(stray);
        Script();

        var response = await Check();

        Assert.False(response.Ready);
        Assert.Equal(
            $"the newest ready is at {Old}, the head is {Head}; ignored the ready from t1-api at {Head}: t1-ui sent the first ready for #190, so only its readies count",
            Detail(response, "ready"));
    }

    // The undo for a stray first ready: meta marks it not-owner, the next sender owns the readies, and readies it sent before
    // the mark count. A later stray ready from the marked sender is ignored and named.
    [Fact, Trait("Lane", "unit")]
    public async Task A_first_ready_marked_not_owner_owns_nothing_so_the_next_sender_owns_the_readies()
    {
        await Team();
        var stray = await Sent("t1-ui", ReadyBody(sha: Old));
        await Inbox("t1-api", ReadyBody());
        await Inbox("t1-ui", ReadyBody(sha: Old));
        await NotOwner(stray);
        Script();

        var response = await Check();

        Assert.True(response.Ready);
        Assert.Equal(
            $"ready at {Head}; ignored the ready from t1-ui at {Old}: t1-api sent the first ready for #190, so only its readies count",
            Detail(response, "ready"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Marking_a_stray_first_ready_not_owner_lets_the_real_lanes_earlier_ready_count()
    {
        await Team();
        var stray = await Sent("t1-ui", ReadyBody(sha: Old));
        await Inbox("t1-api", ReadyBody());
        await NotOwner(stray);
        Script();

        var response = await Check();

        Assert.True(response.Ready);
        Assert.Equal($"ready at {Head}", Detail(response, "ready"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_ready_marked_not_owner_is_no_proof_even_when_it_is_the_newest_and_names_the_head()
    {
        await Team();
        await Inbox("t1-api", ReadyBody(sha: Old));
        var stray = await Sent(string.Empty, ReadyBody());
        await NotOwner(stray);
        Script();

        var response = await Check();

        Assert.False(response.Ready);
        Assert.Equal($"the newest ready is at {Old}, the head is {Head}", Detail(response, "ready"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_deferred_first_ready_still_owns_the_readies()
    {
        await Team();
        var first = await Sent("t1-api", ReadyBody(sha: Old));
        await Inbox("t1-ui", ReadyBody());
        await Defer(first);
        Script();

        var response = await Check();

        Assert.False(response.Ready);
        Assert.Equal(
            $"the newest ready is at {Old}, the head is {Head}; ignored the ready from t1-ui at {Head}: t1-api sent the first ready for #190, so only its readies count",
            Detail(response, "ready"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task With_every_ready_dismissed_the_first_still_owns()
    {
        await Team();
        var first = await Sent("t1-api", ReadyBody(sha: Old));
        var second = await Sent("t1-ui", ReadyBody());
        await Dismiss(first);
        await Dismiss(second);
        Script();

        var response = await Check();

        Assert.False(response.Ready);
        Assert.Equal(
            $"the newest ready is at {Old}, the head is {Head}; ignored the ready from t1-ui at {Head}: t1-api sent the first ready for #190, so only its readies count",
            Detail(response, "ready"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task With_every_ready_marked_not_owner_there_is_no_ready_at_all()
    {
        await Team();
        var first = await Sent("t1-api", ReadyBody(sha: Old));
        var second = await Sent("t1-ui", ReadyBody());
        await NotOwner(first);
        await NotOwner(second);
        Script();

        var response = await Check();

        Assert.False(response.Ready);
        Assert.Equal("no ready message for #190 naming a sha", Detail(response, "ready"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Outside_counts_mode_a_ready_marked_not_owner_is_no_proof_either()
    {
        await Team(ReviewConfig.OkMode);
        await Inbox("t1-ideas", $"OK #190 at {Head}");
        await Inbox("t1-api", ReadyBody());
        var stray = await Sent("t1-ui", ReadyBody(sha: Old));
        await NotOwner(stray);
        Script();

        var response = await Check();

        Assert.Equal($"ready at {Head}", Detail(response, "ready"));
    }
}
