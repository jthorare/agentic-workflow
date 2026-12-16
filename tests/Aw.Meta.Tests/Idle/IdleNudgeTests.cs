using Aw.Meta.Core;
using Aw.Meta.Core.Config;
using Aw.Meta.Core.Messages;
using Aw.Meta.Core.Obligations;
using Aw.Meta.Features.LaneSend;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.Idle;

// #4913: a lane the watch reports idle is owed a nudge until the meta sends it something; repeated reports go to the owner queue.
public sealed class IdleNudgeTests
{
    private readonly MetaWorld _world = new();

    // Lanes api (Claude) and codex (another CLI); limit 20m, escalate after 2.
    private async Task Team(int escalateAfter = 2)
    {
        await _world.Ready();
        _ = await _world.Config.Save(new TeamConfig("t1", "/work", ["meta", "api", "codex"], "meta") { Idle = new IdleConfig("20m", escalateAfter: escalateAfter) }, CancellationToken.None);
    }

    // A Claude lane at an empty prompt whose transcript was last written at the given minute.
    private void IdleClaude(string lane, int lastWrite)
    {
        _world.Panes.Put("t1-" + lane, "claude");
        _world.Sessions.Add(A.Live("t1-" + lane, "s-" + lane));
        _world.ClaudeTranscripts.Put("s-" + lane, "{}\n", A.At(lastWrite));
    }

    private async Task<IReadOnlyList<string>> Check()
    {
        var team = (await _world.Config.Load(CancellationToken.None)).Value;
        return await _world.Idle.Check(team, CancellationToken.None);
    }

    // Two looks, two minutes apart: the second reports a lane already past its limit.
    private async Task<IReadOnlyList<string>> TwoLooks()
    {
        _ = await Check();
        _world.Clock.Advance(TimeSpan.FromMinutes(2));
        return await Check();
    }

    private async Task<IReadOnlyList<Obligation>> Nudges() =>
        [.. (await _world.Reader.Open("meta", _world.Clock.GetUtcNow(), CancellationToken.None)).Value.Where(static o => o.Kind == ObligationKind.Nudge)];

    [Fact, Trait("Lane", "unit")]
    public async Task LANE_IDLE_opens_a_nudge_with_the_canned_text_and_a_SendMessage_settles_it()
    {
        await Team();
        IdleClaude("api", lastWrite: 30);

        Assert.Equal(["LANE IDLE api 32m"], await TwoLooks());

        var nudge = Assert.Single(await Nudges());
        Assert.Equal("api", nudge.Key);
        Assert.Contains("SendMessage to t1-api", nudge.NextCommand, StringComparison.Ordinal);
        Assert.Contains("You've been idle 32m. If you're waiting on the owner: put the question in the owner queue, take the default you'd recommend, and keep going.", nudge.NextCommand, StringComparison.Ordinal);

        _ = await _world.Messages.RecordOutbound(new Outbound("t1-api", "your own words", _world.Clock.GetUtcNow()), CancellationToken.None);

        Assert.Empty(await Nudges());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_send_from_before_the_report_does_not_settle_the_nudge()
    {
        await Team();
        IdleClaude("api", lastWrite: 30);
        _ = await _world.Messages.RecordOutbound(new Outbound("t1-api", "earlier", A.At(55)), CancellationToken.None);

        _ = await TwoLooks();

        _ = Assert.Single(await Nudges());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_non_Claude_lane_is_nudged_with_lane_send_and_the_lane_send_settles_it()
    {
        await Team();
        _ = _world.PutLane("codex");
        _ = await _world.Beats.Record("codex", stopped: true, A.At(30), CancellationToken.None);

        Assert.Equal(["LANE IDLE codex 32m"], await TwoLooks());
        Assert.StartsWith("aw-meta lane-send --lane codex --text 'You'\\''ve been idle 32m.", Assert.Single(await Nudges()).NextCommand, StringComparison.Ordinal);

        var sent = await new LaneSendService(_world.Config, _world.LaneFiles, _world.LaneMail, _world.Messages, _world.Beats, _world.Panes, _world.Clock)
            .Handle(new LaneSendRequest("codex", "pick the next item"), CancellationToken.None);

        Assert.True(sent.IsSuccess, sent.IsError ? sent.Error.Message : string.Empty);
        Assert.Empty(await Nudges());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_lane_seen_busy_settles_its_nudge_and_prints_LANE_BUSY()
    {
        await Team();
        IdleClaude("api", lastWrite: 30);
        _ = await TwoLooks();
        _world.Panes.Show("t1-api", "⏺ Working\n✻ Thinking… (esc to interrupt)\n" + new string('─', 20) + "\n❯ \n" + new string('─', 20) + "\n");

        Assert.Equal(["LANE BUSY api"], await Check());
        Assert.Empty(await Nudges());
        Assert.True(string.IsNullOrEmpty((await _world.Values.Get(KvKeys.IdleNudges, CancellationToken.None)).Value));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_second_report_in_a_row_puts_the_lane_in_the_owner_queue()
    {
        await Team(escalateAfter: 2);
        IdleClaude("api", lastWrite: 30);
        _ = await TwoLooks();
        _world.Clock.Advance(TimeSpan.FromMinutes(20));

        var lines = await TwoLooks();

        Assert.Equal(["LANE IDLE api 54m", "LANE IDLE ESCALATED api: idle 2 times despite nudges; owner queue q1"], lines);
        var question = Assert.Single((await _world.Owner.List(includeAnswered: false, CancellationToken.None)).Value);
        Assert.Equal("meta", question.AskedBy);
        Assert.Equal("lane api idle 2 times despite nudges (idle 54m now)", question.Text);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_meta_lane_and_a_lane_set_off_are_never_checked()
    {
        await Team();
        _ = await _world.Config.Save(new TeamConfig("t1", "/work", ["meta", "api"], "meta") { Idle = new IdleConfig(lanes: new Dictionary<string, string>(StringComparer.Ordinal) { ["api"] = IdleConfig.Off }) }, CancellationToken.None);
        IdleClaude("api", lastWrite: 0);
        IdleClaude("meta", lastWrite: 0);

        Assert.Empty(await TwoLooks());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_remote_lane_the_listing_holds_idle_is_reported_and_nudged_by_SendMessage()
    {
        await _world.Ready();
        _ = await _world.Config.Save(new TeamConfig("t1", "/work", ["meta", "mac"], "meta") { Idle = new IdleConfig("20m", remote: ["mac"]) }, CancellationToken.None);
        _world.Sessions.Add(A.Live("t1-mac", "s-mac"));
        _ = await Check();
        _world.Clock.Advance(TimeSpan.FromMinutes(20));

        Assert.Equal(["LANE IDLE mac 22m"], await TwoLooks());
        Assert.Contains("SendMessage to t1-mac", Assert.Single(await Nudges()).NextCommand, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_remote_lane_the_listing_doesnt_hold_is_LANE_IDLE_question_since_its_last_message_with_no_nudge()
    {
        await _world.Ready();
        _ = await _world.Config.Save(new TeamConfig("t1", "/work", ["meta", "mac"], "meta") { Idle = new IdleConfig("20m", remote: ["mac"]) }, CancellationToken.None);
        _ = await _world.Messages.RecordInbound("/t/meta.jsonl", 1, [A.Inbox("m1", "t1-mac", "STATUS: waiting", minute: 30)], CancellationToken.None);

        Assert.Equal(["LANE IDLE? mac 32m since its last message"], await TwoLooks());
        Assert.Empty(await Nudges());
    }
}
