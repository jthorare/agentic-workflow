using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Testing.Workflow;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A red check on a card's pull request reaches the card's own agent (issue 6003): in its own conversation, once per key, and never beside a second agent.</summary>
public sealed partial class CardReplyServiceTests
{
    private const string Red = "[From an event of the card's pull request. " + Fence
        + "CI is red on acme/app#4 at commit abc1234. Read the failing checks, fix them on the pull request's branch and push. "
        + "If the base branch fails the same check, don't fix it here; say so on the card.";

    [Fact]
    public async Task A_red_check_waits_for_the_end_of_the_running_agents_turn()
    {
        var (w, first, asked) = await Running();

        var woken = await first.Messenger.Tell(Check(), _card, Token);
        Assert.Empty(w.Terminal.Sent);
        Rest(w, first, asked.Launch);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal(BoardWakeBranch.Told, woken.Value?.Branch);
        Assert.Equal([Red], w.Terminal.Sent);
        _ = Assert.Single(await Requests(w));
    }

    // why: text typed before the agent has started can get lost (#6931)
    [Fact]
    public async Task A_red_check_waits_until_the_agent_has_started()
    {
        var (w, first, asked) = await Running();
        _ = w.Files.Reporting.Remove(asked.Launch);
        w.Files.Await(asked.Launch);

        _ = await first.Messenger.Tell(Check(), _card, Token);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        var typedEarly = w.Terminal.Sent.Count;
        w.Files.Start(asked.Launch);
        w.Slice.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal(0, typedEarly);
        Assert.Equal([Red], w.Terminal.Sent);
    }

    [Fact]
    public async Task The_same_check_twice_reaches_the_agent_once()
    {
        var (w, first, asked) = await Running();

        _ = await first.Messenger.Tell(Check(), _card, Token);
        var again = await first.Messenger.Tell(Check(run: 2), _card, Token);
        Rest(w, first, asked.Launch);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        _ = await first.Messenger.Tell(Check(run: 3), _card, Token);
        Rest(w, first, asked.Launch);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal(BoardWakeBranch.Told, again.Value?.Branch);
        Assert.Equal([Red], w.Terminal.Sent);
    }

    [Fact]
    public async Task A_red_check_brings_back_the_ended_agents_own_conversation()
    {
        var (w, first, asked) = await Running();
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });

        var woken = await first.Messenger.Tell(Check(), _card, Token);
        _ = await first.Messenger.Tell(Check(run: 2), _card, Token);

        Assert.Equal(BoardWakeBranch.Told, woken.Value?.Branch);
        var requests = await Requests(w);
        Assert.Equal([LaunchMode.Open, LaunchMode.Resume], requests.Select(static r => r.Mode));
        Assert.Equal(asked.Launch, requests[^1].Resumes);
        var kept = Assert.Single((await w.Wakes.Open(_card, Token)).Value, static m => m.Payload.Length > 0);
        Assert.Equal((Red, "checks:abc1234"), (kept.Payload, kept.EventKey));

        first.Views.Launches.Add(Running(requests[^1]));
        _ = w.Files.Reporting.Add(requests[^1].Launch);
        Rest(w, first, requests[^1].Launch);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal([Red], w.Terminal.Sent);
        Assert.Equal(requests[^1].Launch.Value, (await w.Wakes.Find(kept.Request, Token)).Value!.Launch);
    }

    [Fact]
    public async Task A_conflict_is_told_once_per_head_and_base()
    {
        var (w, first, _) = await Running();

        _ = await first.Messenger.Tell(Check() with { Conflict = true, BaseSha = "ba5e111" }, _card, Token);
        _ = await first.Messenger.Tell(Check(run: 2) with { Conflict = true, BaseSha = "ba5e111" }, _card, Token);
        _ = await first.Messenger.Tell(Check(run: 3) with { Conflict = true, BaseSha = "ba5e222" }, _card, Token);

        var kept = (await w.Wakes.Open(_card, Token)).Value.Where(static m => m.Payload.Length > 0).ToList();
        Assert.Equal(["conflict:abc1234:ba5e111", "conflict:abc1234:ba5e222"], kept.Select(static m => m.EventKey), StringComparer.Ordinal);
        Assert.All(kept, static m => Assert.Contains("conflicts with its base branch", m.Payload, StringComparison.Ordinal));
        _ = Assert.Single(await Requests(w));
    }

    [Fact]
    public async Task An_agent_that_is_not_proven_gone_gets_no_second_one_beside_it()
    {
        var (w, first, asked) = await Running();
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Ended(SessionEndReason.Lost) with { Id = asked.Launch, Item = asked.Item });

        var woken = await first.Messenger.Tell(Check(), _card, Token);

        Assert.Equal((BoardWakeBranch.Skip, true), (woken.Value?.Branch, woken.Value?.AskAgain));
        _ = Assert.Single(await Requests(w));
    }

    [Fact]
    public async Task A_step_waits_for_the_agent_that_a_red_check_line_brings_back_and_not_for_ever()
    {
        var (w, first, asked) = await Running();
        var seat = await StepSeat(w, first, new FakeLauncher());
        var woken = await first.Messenger.Tell(Check(), _card, Token);
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Ended(SessionEndReason.Idle) with { Id = asked.Launch, Item = asked.Item });
        first.Scan(there: null);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        var whileItComes = await seat.Claim();

        var back = (await Requests(w))[^1];
        first.Views.Launches.Add(Running(back));
        _ = w.Files.Reporting.Add(back.Launch);
        Rest(w, first, back.Launch);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Ended(SessionEndReason.Idle) with { Id = asked.Launch, Item = asked.Item });
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = back.Launch, Item = back.Item, Mode = LaunchMode.Resume, Resumes = asked.Launch, Sequence = 2 });
        first.Scan(there: null);
        var afterwards = await seat.Claim();

        Assert.Equal((BoardWakeBranch.Told, CardWaits.Starting, null), (woken.Value?.Branch, whileItComes, afterwards));
        Assert.Equal([Red], w.Terminal.Sent);
    }

    [Fact]
    public async Task A_red_check_held_for_a_repo_outside_the_settings_ends_the_step_and_is_sent_once()
    {
        var (w, first, asked) = await Running();
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, Repo = RepoName.From("app") });
        await Repos(w, "web");

        var woken = await first.Messenger.Tell(Check(), _card, Token);
        await Repos(w, "app", "web");
        w.Slice.Clock.Advance(TimeSpan.FromSeconds(31));
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        var resumed = (await Requests(w))[^1];
        first.Views.Launches.Add(Running(resumed));
        _ = w.Files.Reporting.Add(resumed.Launch);
        Rest(w, first, resumed.Launch);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        _ = await first.Messenger.Tell(Check(run: 2), _card, Token);
        Rest(w, first, resumed.Launch);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal((BoardWakeBranch.Skip, false), (woken.Value?.Branch, woken.Value?.AskAgain));
        Assert.Contains("isn't in Sindri's settings", woken.Value!.Reason, StringComparison.Ordinal);
        Assert.Equal([Red], w.Terminal.Sent);
        Assert.Equal(2, (await Requests(w)).Count);
    }

    // why: the request that resumes the step's launch is what the step's settings are built from; asked by a workflow, it keeps the step's time limit
    [Fact]
    public async Task A_red_check_brings_back_an_ended_steps_own_conversation_with_its_settings()
    {
        var (w, first, asked) = await Running();
        await Recorded(first.StepWorkflows = new InMemoryWorkflowStore(w.Slice.Clock), first.StepRuns = new InMemoryWorkflowRunStore(w.Slice.Clock), new JsonObject { ["repo"] = "app", ["prompt"] = "go" });
        first.Views.Runs.Add(new WorkflowRunRow(WorkflowRunId.From("dev@3:1"), WorkflowId.From("WF-00000000000000000000000000000003"), 1,
            """{"kind":"board_binding","payload":{"cardId":"crd-1"}}""", "succeeded", Error: null, w.Slice.Clock.GetUtcNow(), EndedAt: w.Slice.Clock.GetUtcNow(), LastNodeId: null, ItemId: null, Sequence: 1));
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, Step = new LaunchStep(Instance: null, State: null, Attempt: null, "dev@3:1", "build") });

        _ = first.Waker();
        var woken = await first.Messenger.Tell(Check(), _card, Token);

        Assert.Equal(BoardWakeBranch.Told, woken.Value?.Branch);
        var requests = await Requests(w);
        Assert.Equal([LaunchMode.Open, LaunchMode.Resume], requests.Select(static r => r.Mode));
        Assert.Equal((asked.Launch, true), (requests[^1].Resumes, requests[^1].ForMessage));
    }

    [Fact]
    public async Task A_red_check_held_for_a_step_that_may_not_come_back_ends_the_step_and_keeps_one_line()
    {
        var (w, first, asked) = await Running();
        var run = WorkflowRunId.From("dev@3:1");
        first.Views.Runs.Add(new WorkflowRunRow(run, WorkflowId.From("WF-00000000000000000000000000000003"), 1,
            """{"kind":"board_binding","payload":{"cardId":"crd-1"}}""", "succeeded", Error: null, w.Slice.Clock.GetUtcNow(), EndedAt: w.Slice.Clock.GetUtcNow(), LastNodeId: null, ItemId: null, Sequence: 1));
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, Step = new LaunchStep(Instance: null, State: null, Attempt: null, run.Value, "build") });

        var woken = await first.Messenger.Tell(Check(), _card, Token);
        _ = await first.Messenger.Tell(Check(run: 2), _card, Token);

        Assert.Equal((BoardWakeBranch.Skip, false), (woken.Value?.Branch, woken.Value?.AskAgain));
        Assert.Contains("doesn't come back by itself", woken.Value!.Reason, StringComparison.Ordinal);
        var kept = Assert.Single((await w.Wakes.Open(_card, Token)).Value, static m => m.Payload.Length > 0);
        Assert.Equal(Red, kept.Payload);
        _ = Assert.Single(await Requests(w));
    }

    [Fact]
    public async Task A_card_that_never_had_an_agent_leaves_the_workflow_to_start_one()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        _ = first.Waker();

        var woken = await first.Messenger.Tell(Check(), _card, Token);

        Assert.True(woken.IsSuccess, woken.IsError ? woken.Error.Message : null);
        Assert.Null(woken.Value);
        Assert.Empty(await Requests(w));
    }

    [Fact]
    public async Task A_run_that_asks_with_no_agent_is_asked_again_and_the_ended_agent_then_gets_the_line_once()
    {
        var (w, first, asked) = await Running();
        first.Views.Launches.Clear();
        first.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });
        var run = await Asks(w, first);

        var waiting = await first.Messenger.Tell(Check(), _card, Token);
        first.Views.Runs.Clear();
        _ = (await first.WorkflowRuns.SetStatus(run, WorkflowRunStatus.Succeeded, outputs: null, error: null, Token)).Value;
        var again = await first.Messenger.Tell(Check(run: 2), _card, Token);

        Assert.Equal((BoardWakeBranch.Skip, true), (waiting.Value?.Branch, waiting.Value?.AskAgain));
        Assert.Equal(BoardWakeBranch.Told, again.Value?.Branch);
        var requests = await Requests(w);
        Assert.Equal([LaunchMode.Open, LaunchMode.Resume], requests.Select(static r => r.Mode));
        first.Views.Launches.Add(Running(requests[^1]));
        _ = w.Files.Reporting.Add(requests[^1].Launch);
        Rest(w, first, requests[^1].Launch);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Rest(w, first, requests[^1].Launch);
        Assert.True((await first.Delivery.Pass(Token)).IsSuccess);
        Assert.Equal([Red], w.Terminal.Sent);
    }

    [Fact]
    public async Task A_line_that_no_agent_will_take_is_dropped_when_the_workflow_starts_one()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        _ = first.Waker();
        var run = await Asks(w, first);

        var waiting = await first.Messenger.Tell(Check(), _card, Token);
        first.Views.Runs.Clear();
        _ = (await first.WorkflowRuns.SetStatus(run, WorkflowRunStatus.Succeeded, outputs: null, error: null, Token)).Value;
        var none = await first.Messenger.Tell(Check(run: 2), _card, Token);
        Assert.True((await first.Messenger.Drop(Check(run: 2), _card, Token)).IsSuccess);

        Assert.Equal(BoardWakeBranch.Skip, waiting.Value?.Branch);
        Assert.Null(none.Value);
        Assert.Empty((await w.Wakes.Open(_card, Token)).Value);
    }

    // a run of the card that waits at a step which asks the owner
    private static async Task<WorkflowRunId> Asks(World w, Never first)
    {
        var id = WorkflowRunId.From("nightly@3:12");
        var node = NodeId.From("signoff");
        var trigger = """{"kind":"board_binding","payload":{"cardId":"crd-1"}}""";
        var run = new WorkflowRun(id, WorkflowId.From("WF-00000000000000000000000000000001"), 3, trigger, WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, KnownInstants.Epoch, EndedAt: null);
        _ = (await first.WorkflowRuns.Insert(run, Token)).Value;
        _ = (await first.WorkflowRuns.RecordNodeRun(new NodeRun(id, node, 0, NodeRunStatus.Running, Input: null, Output: null, Truncated: false, Error: null, Usage: null), Token)).Value;
        var question = new WorkflowQuestionPayload(id, node, "Approve the design?", ["approve-build", "hold"], "hold", TimeoutAt: null, "service:workflow");
        _ = (await w.Ledger.Append(w.Slice.Events.Entry(EventTypes.WorkflowQuestion, question, QuestionAsks.Key(EventTypes.WorkflowQuestion, id, node)), w.Slice.Held.Current!, Token)).Value;
        first.Views.Runs.Add(new WorkflowRunRow(id, run.WorkflowId, 3, trigger, "running", Error: null, KnownInstants.Epoch, EndedAt: null, LastNodeId: node, ItemId: null, Sequence: 1));
        return id;
    }

    private static BoardWakeAsk Check(int run = 1) =>
        new(WorkflowRunId.Of(WorkflowSlug.From("event-pr-ci-failed"), 1, run), NodeId.From("wake"), "acme/app#4", "abc1234");
}
