using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Redaction;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Answers;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Core.Triage;
using Aw.Sindri.Features.AnswerQuestion;
using Aw.Sindri.Host.Models;
using Aw.Sindri.Infrastructure.Text;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.AnswerQuestion;

/// <summary>'sindri answer': an answer reaches the run's workflow and the ledger says who gave it; an unknown, ended or bad answer is refused.</summary>
[Lane(TestLane.Unit)]
public sealed class AnswerQuestionServiceTests
{
    private static readonly WorkflowId _workflow = WorkflowId.From("WF-00000000000000000000000000000001");
    private static readonly WorkflowSlug _slug = WorkflowSlug.From("morning-check");
    private static readonly NodeId _ask = NodeId.From("ask");

    private readonly FakeTimeProvider _clock = new();
    private readonly InMemoryWorkflowRunStore _runs;
    private readonly FakeGraphRunAnswerer _answerer = new();
    private readonly TypedReplies _terminal = new();
    private readonly SliceHarness _h = new();
    private readonly ViewsHarness _v = new();
    private readonly AnswerQuestionService _service;

    public AnswerQuestionServiceTests()
    {
        _runs = new InMemoryWorkflowRunStore(_clock);
        _service = new AnswerQuestionService(new CallerAnswers(new QuestionDelivery(_runs, new QuestionAsks(_v.Views, _h.Store, _h.Events), new AnswerRoutes(_answerer, new ResultFileTerminal(_terminal, _h.Store, _h.Events)), _h.Store, _h.Held, _h.Events, new RedactingScrubber(Redactor.Default)), _h.Callers, _v.Views));
    }

    private async ValueTask<Kernel.Result<AnswerQuestionResponse>> AsHuman(AnswerQuestionRequest request)
    {
        using var scope = _h.Callers.Enter(A.Caller().Human().Build());
        return await _service.Handle(request, Token);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_answer_is_delivered_to_the_workflow_and_recorded_with_who_gave_it()
    {
        _ = await _h.HoldLease();
        var run = await Insert(1, WorkflowRunStatus.Running);

        var result = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, "ship it", Choice: null, "owner"));

        Assert.True(result.IsSuccess);
        Assert.Equal(("ship it", "owner"), (result.Value.Answer, result.Value.AnsweredBy));
        Assert.Equal([new GraphAnswer(run.Id, _ask, "ship it", Choice: null, "owner")], _answerer.Answers);
        var recorded = Assert.Single(_h.Store.Events);
        Assert.Equal(EventTypes.WorkflowAnswered, recorded.Envelope.Type);
        Assert.Equal($"workflow.answered:{run.Id.Value}:ask", recorded.IdempotencyKey);
        var payload = JsonNode.Parse(recorded.Envelope.Payload)!;
        Assert.Equal(("ship it", "owner"), (payload["answer"]!.GetValue<string>(), payload["by"]!.GetValue<string>()));
    }

    [Fact]
    public async Task An_agents_question_is_answered_in_its_session_and_a_second_one_can_follow()
    {
        var grant = await _h.HoldLease();
        var run = await Insert(11, WorkflowRunStatus.Running);
        var launch = LaunchId.From("LCH-00000000000000000000000000000001");
        var waiting = new LaunchOwnerWaiting(launch, ItemId.From("ITM-" + new string('a', 32)), "question", "Rerun?", "/home/nodes/one/.sindri-out/result-one.json");
        _ = await _h.Store.Append(_h.Events.Entry(EventTypes.LaunchOwnerWaiting, waiting, $"launch.owner-waiting:{launch.Value}:1"), grant, Token);
        _ = await _h.Store.Append(_h.Events.Entry(EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(run.Id, _ask, "Rerun?", [], Default: null, TimeoutAt: null, "service:workflow") { Launch = launch }, $"workflow.question:{run.Id.Value}:ask"), grant, Token);

        var first = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, "yes, rerun", Choice: null, "owner"));
        _ = await _h.Store.Append(_h.Events.Entry(EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(run.Id, _ask, "A third fix?", [], Default: null, TimeoutAt: null, "service:workflow") { Launch = launch }, $"workflow.question:{run.Id.Value}:ask:q2"), grant, Token);
        var second = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, "no", Choice: null, "owner"));

        Assert.True(first.IsSuccess && second.IsSuccess);
        const string Overwrite = " Then overwrite /home/nodes/one/.sindri-out/result-one.json with your final result JSON, without a \"waiting\" key.";
        Assert.Equal([(launch, "yes, rerun" + Overwrite), (launch, "no" + Overwrite)], _terminal.Sent);
        Assert.Empty(_answerer.Answers);
        Assert.Equal([$"workflow.answered:{run.Id.Value}:ask", $"workflow.answered:{run.Id.Value}:ask:q2"],
            _h.Store.Events.Where(static e => string.Equals(e.Envelope.Type, EventTypes.WorkflowAnswered, StringComparison.Ordinal)).Select(static e => e.IdempotencyKey), StringComparer.Ordinal);
    }

    [Fact]
    public async Task An_answer_to_an_agents_earlier_question_is_refused_and_never_typed()
    {
        var grant = await _h.HoldLease();
        var run = await Insert(13, WorkflowRunStatus.Running);
        var launch = LaunchId.From("LCH-00000000000000000000000000000001");
        var shown = (await _h.Store.Append(_h.Events.Entry(EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(run.Id, _ask, "Rerun?", [], Default: null, TimeoutAt: null, "service:workflow") { Launch = launch }, $"workflow.question:{run.Id.Value}:ask"), grant, Token)).Value.Sequence;
        _ = await _h.Store.Append(_h.Events.Entry(EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(run.Id, _ask, "Delete it?", [], Default: null, TimeoutAt: null, "service:workflow") { Launch = launch }, $"workflow.question:{run.Id.Value}:ask:q2"), grant, Token);

        var result = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, "yes", Choice: null, "owner", Ask: shown));

        Assert.Equal(SindriErrors.HomeAskSuperseded.Code, result.Error.Code);
        Assert.Empty(_terminal.Sent);
    }

    [Theory]
    [InlineData(CardReplySend.Unchecked, true)]
    [InlineData(CardReplySend.Unknown, false)]
    public async Task A_send_that_cannot_be_confirmed_is_never_typed_twice(CardReplySend typed, bool answers)
    {
        var grant = await _h.HoldLease();
        var run = await Insert(12, WorkflowRunStatus.Running);
        var launch = LaunchId.From("LCH-00000000000000000000000000000001");
        _ = await _h.Store.Append(_h.Events.Entry(EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(run.Id, _ask, "Rerun?", [], Default: null, TimeoutAt: null, "service:workflow") { Launch = launch }, $"workflow.question:{run.Id.Value}:ask"), grant, Token);
        _terminal.Result = typed;

        var first = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, "yes", Choice: null, "owner"));
        _answerer.Fail = SindriErrors.GraphNotWaiting.With("'ask' is not waiting for an answer");
        var again = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, "yes", Choice: null, "owner"));

        Assert.Equal(answers, first.IsSuccess);
        Assert.True(again.IsError);
        _ = Assert.Single(_terminal.Sent);
    }

    [Theory]
    [InlineData("session:mcp", false)]
    [InlineData("human:mate", false)]
    [InlineData("service:triage", false)]
    [InlineData("human:ui", true)]
    public async Task A_question_for_the_owner_only_stays_open_until_the_owner_answers_it(string by, bool taken)
    {
        var grant = await _h.HoldLease();
        var run = await Insert(21, WorkflowRunStatus.Running);
        var node = new AskOwnerBlock(new PostedQuestions(ask => new LedgerQuestionPort(_h.Store, _h.Held, _h.Events, _h.Callers, new RedactingScrubber(Redactor.Default), new ForbiddenTriage(), _h.Store).Post(ask, Token)), _clock);
        var context = new BlockContext(run.Id, _ask, new JsonObject { ["question"] = "Merge it?", ["humanOnly"] = true }, [], static _ => null);
        Assert.True((await node.Execute(context, Token)).IsSuccess);

        var answered = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, "merge", Choice: null, by));

        Assert.NotEqual(default, grant);
        Assert.Equal(taken, answered.IsSuccess);
        Assert.Equal(taken ? null : SindriErrors.AuthRefused.Code, answered.IsError ? answered.Error.Code : null);
        Assert.Equal(taken ? 1 : 0, _answerer.Answers.Count);
    }

    private sealed class PostedQuestions(Func<QuestionAsk, ValueTask<Kernel.Result<Kernel.Unit>>> post) : IQuestionPort
    {
        public ValueTask<Kernel.Result<Kernel.Unit>> Post(QuestionAsk ask, CancellationToken cancellationToken) => post(ask);
    }

    private sealed class ForbiddenTriage : IInboxTriageScheduler
    {
        public void Schedule(WorkflowQuestionPayload question, int attempt) => throw new InvalidOperationException("no model is asked about a question for the owner only");
    }

    private sealed class TypedReplies : ICardReplyTerminal
    {
        public CardReplySend Result { get; set; } = CardReplySend.Sent;

        public List<(LaunchId Launch, string Line)> Sent { get; } = [];

        public ValueTask<TerminalInput> Input(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(TerminalInput.Ready);

        public ValueTask<bool> HasEmptyBox(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(true);

        public ValueTask<bool> HasDrawn(LaunchId launch, CancellationToken cancellationToken) => ValueTask.FromResult(true);

        public ValueTask<bool> Holds(LaunchId launch, string line, CancellationToken cancellationToken) => ValueTask.FromResult(false);

        public ValueTask<CardReplySend> Send(LaunchId launch, string line, CancellationToken cancellationToken)
        {
            Sent.Add((launch, line));
            return ValueTask.FromResult(Result);
        }
    }

    [Fact]
    public async Task A_loop_items_answer_goes_to_the_workflow_its_question_recorded()
    {
        _ = await _h.HoldLease();
        var run = await Insert(7, WorkflowRunStatus.Running);
        await _v.Apply([Recorded.Of(_v.Slice.Events, EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(run.Id, _ask, "Ship b?", [], Default: null, TimeoutAt: null, "service:workflow") { Item = 2, BatchWorkflow = $"{run.Id.Value}/each/1" }, 1)]);

        var result = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, "yes", Choice: null, "owner", Item: 2));

        Assert.True(result.IsSuccess);
        var given = Assert.Single(_answerer.Answers);
        Assert.Equal((2, $"{run.Id.Value}/each/1"), (given.Item, given.BatchWorkflow));
        Assert.Equal($"workflow.answered:{run.Id.Value}:ask:2", Assert.Single(_h.Store.Events).IdempotencyKey);
        Assert.Equal(2, JsonNode.Parse(Assert.Single(_h.Store.Events).Envelope.Payload)!["item"]!.GetValue<int>());
    }

    [Fact]
    public async Task A_loop_items_answer_finds_its_batch_workflow_in_the_ledger_when_the_needs_you_row_is_not_there_yet()
    {
        var grant = await _h.HoldLease();
        var run = await Insert(9, WorkflowRunStatus.Running);
        _ = await _h.Store.Append(_h.Events.Entry(EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(run.Id, _ask, "Ship b?", [], Default: null, TimeoutAt: null, "service:workflow") { Item = 2, BatchWorkflow = $"{run.Id.Value}/each/1" }, $"workflow.question:{run.Id.Value}:ask:2"), grant, Token);

        var result = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, "yes", Choice: null, "owner", Item: 2));

        Assert.True(result.IsSuccess);
        Assert.Equal($"{run.Id.Value}/each/1", Assert.Single(_answerer.Answers).BatchWorkflow);
    }

    [Fact]
    public async Task Another_answer_to_an_answered_loop_item_is_the_workflows_to_refuse_and_records_nothing_more()
    {
        var grant = await _h.HoldLease();
        var run = await Insert(10, WorkflowRunStatus.Running);
        _ = await _h.Store.Append(_h.Events.Entry(EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(run.Id, _ask, "Ship b?", [], Default: null, TimeoutAt: null, "service:workflow") { Item = 2, BatchWorkflow = $"{run.Id.Value}/each/1" }, $"workflow.question:{run.Id.Value}:ask:2"), grant, Token);
        _ = await _h.Store.Append(_h.Events.Entry(EventTypes.WorkflowAnswered, new WorkflowAnsweredPayload(run.Id, _ask, "yes", "owner") { Item = 2 }, $"workflow.answered:{run.Id.Value}:ask:2"), grant, Token);

        _answerer.Fail = SindriErrors.GraphNotWaiting.With("'ask' is not waiting for an answer");

        var result = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, "no", Choice: null, "owner", Item: 2));

        Assert.Equal(SindriErrors.GraphNotWaiting.Code, result.Error.Code);
        _ = Assert.Single(_h.Store.Events, static e => string.Equals(e.Envelope.Type, EventTypes.WorkflowAnswered, StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_answer_for_an_item_nobody_asked_for_is_refused_and_records_nothing()
    {
        _ = await _h.HoldLease();
        var run = await Insert(8, WorkflowRunStatus.Running);

        var result = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, "yes", Choice: null, "owner", Item: 3));

        Assert.Equal(SindriErrors.GraphNotWaiting.Code, result.Error.Code);
        Assert.Empty(_answerer.Answers);
        Assert.Empty(_h.Store.Events);
    }

    [Fact]
    public async Task An_agent_session_answers_a_low_risk_question_and_the_answer_carries_its_actor()
    {
        _ = await _h.HoldLease();
        var run = await Insert(2, WorkflowRunStatus.Running);
        await _v.Fold(EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(run.Id, _ask, "Which style?", ["short", "long"], Default: null, TimeoutAt: null, "service:workflow"));
        using var scope = _h.Callers.Enter(A.Caller().Session().Build());

        var result = await _service.Handle(new AnswerQuestionRequest(run.Id, _ask, Text: null, "short", "session:abc123"), Token);

        Assert.True(result.IsSuccess);
        Assert.Equal("session:abc123", Assert.Single(_answerer.Answers).By);
    }

    [Theory]
    [InlineData("Deploy to prod?", null)]
    [InlineData("Which style?", "push")]
    [InlineData("Which style?", "nuke-the-cache")]
    public async Task A_session_answers_a_high_risk_question(string question, string? action)
    {
        _ = await _h.HoldLease();
        var run = await Insert(2, WorkflowRunStatus.Running);
        await _v.Fold(EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(run.Id, _ask, question, ["yes", "no"], Default: null, TimeoutAt: null, "service:workflow") { Action = action });
        using var scope = _h.Callers.Enter(A.Caller().Session().Build());

        var result = await _service.Handle(new AnswerQuestionRequest(run.Id, _ask, Text: null, "yes", "session:abc123"), Token);

        Assert.True(result.IsSuccess);
        Assert.Equal("session:abc123", Assert.Single(_answerer.Answers).By);
    }

    [Fact]
    public async Task A_paired_device_answers_a_high_risk_question_and_a_caller_with_no_device_is_refused_before_anything_is_stored()
    {
        _ = await _h.HoldLease();
        var run = await Insert(2, WorkflowRunStatus.Running);
        await _v.Fold(EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(run.Id, _ask, "Deploy to prod?", ["yes", "no"], Default: null, TimeoutAt: null, "service:workflow"));
        var ids = new SequentialIdGenerator();
        var phone = CallerContext.Remote(DeviceId.New(ids), ids);

        using (_h.Callers.Enter(CallerContext.Remote(device: null, ids)))
        {
            var refused = await _service.Handle(new AnswerQuestionRequest(run.Id, _ask, Text: null, "yes", "remote:pairing"), Token);
            Assert.Equal(SindriErrors.TriageHighRisk.Code, refused.Error.Code);
            Assert.Empty(_answerer.Answers);
            Assert.Empty(_h.Store.Events);
        }

        using var scope = _h.Callers.Enter(phone);
        var answered = await _service.Handle(new AnswerQuestionRequest(run.Id, _ask, Text: null, "yes", phone.Actor), Token);

        Assert.True(answered.IsSuccess);
        Assert.Equal(phone.Actor, Assert.Single(_answerer.Answers).By);
    }

    // why: a service is not the owner and not an agent session, so it never says yes to a push, a merge or a deploy
    [Fact]
    public async Task A_service_is_refused_a_high_risk_question_before_anything_is_stored()
    {
        _ = await _h.HoldLease();
        var run = await Insert(2, WorkflowRunStatus.Running);
        await _v.Fold(EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(run.Id, _ask, "Deploy to prod?", ["yes", "no"], Default: null, TimeoutAt: null, "service:workflow"));
        using var scope = _h.Callers.Enter(A.Caller().Service("host").Build());

        var refused = await _service.Handle(new AnswerQuestionRequest(run.Id, _ask, Text: null, "yes", "service:host"), Token);

        Assert.Equal(SindriErrors.TriageHighRisk.Code, refused.Error.Code);
        Assert.Empty(_answerer.Answers);
        Assert.Empty(_h.Store.Events);
    }

    [Fact]
    public async Task A_session_answers_a_question_the_views_do_not_know_yet()
    {
        _ = await _h.HoldLease();
        var run = await Insert(2, WorkflowRunStatus.Running);
        using var scope = _h.Callers.Enter(A.Caller().Session().Build());

        var result = await _service.Handle(new AnswerQuestionRequest(run.Id, _ask, Text: null, "yes", "session:abc123"), Token);

        Assert.True(result.IsSuccess);
        Assert.Equal("session:abc123", Assert.Single(_answerer.Answers).By);
    }

    [Fact]
    public async Task The_owner_answers_a_high_risk_question()
    {
        _ = await _h.HoldLease();
        var run = await Insert(2, WorkflowRunStatus.Running);
        await _v.Fold(EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(run.Id, _ask, "Deploy to prod?", ["yes", "no"], Default: null, TimeoutAt: null, "service:workflow"));

        var result = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, Text: null, "yes", "owner"));

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task A_secret_in_the_answer_is_scrubbed_in_the_ledger_row_but_reaches_the_workflow_as_given()
    {
        _ = await _h.HoldLease();
        var run = await Insert(4, WorkflowRunStatus.Running);
        var secret = "ghp_" + new string('a', 36);

        var result = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, $"token is {secret}", Choice: null, "owner"));

        Assert.True(result.IsSuccess);
        Assert.DoesNotContain(secret, Assert.Single(_h.Store.Events).Envelope.Payload, StringComparison.Ordinal);
        Assert.Equal($"token is {secret}", Assert.Single(_answerer.Answers).Text);
    }

    [Fact]
    public async Task A_note_reaches_the_workflow_as_given_and_the_ledger_row_scrubbed()
    {
        _ = await _h.HoldLease();
        var run = await Insert(20, WorkflowRunStatus.Running);
        var secret = "ghp_" + new string('a', 36);

        var result = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, Text: null, "yes", "owner") { Note = $"use {secret}" });

        Assert.True(result.IsSuccess);
        Assert.Equal($"use {secret}", Assert.Single(_answerer.Answers).Note);
        var note = JsonNode.Parse(Assert.Single(_h.Store.Events).Envelope.Payload)!["note"]!.GetValue<string>();
        Assert.StartsWith("use ", note, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, note, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  \n ")]
    public async Task A_blank_note_is_no_note(string? note)
    {
        _ = await _h.HoldLease();
        var run = await Insert(21, WorkflowRunStatus.Running);

        var result = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, "ship it", Choice: null, "owner") { Note = note });

        Assert.True(result.IsSuccess);
        Assert.Null(Assert.Single(_answerer.Answers).Note);
        Assert.DoesNotContain("\"note\"", Assert.Single(_h.Store.Events).Envelope.Payload, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_note_is_not_an_answer_by_itself()
    {
        _ = await _h.HoldLease();
        var run = await Insert(22, WorkflowRunStatus.Running);

        var result = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, Text: null, Choice: null, "owner") { Note = "after the freeze" });

        Assert.Equal(SindriErrors.InvalidInput.Code, result.Error.Code);
        Assert.Empty(_answerer.Answers);
        Assert.Empty(_h.Store.Events);
    }

    [Theory]
    [InlineData("a", 16_001)]
    [InlineData("\U0001F600", 8_000)]
    public async Task A_note_too_long_or_too_big_to_keep_is_refused_and_the_question_stays_open(string unit, int times)
    {
        _ = await _h.HoldLease();
        var run = await Insert(23, WorkflowRunStatus.Running);

        var result = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, Text: null, "yes", "owner") { Note = string.Concat(Enumerable.Repeat(unit, times)) });

        Assert.Equal(SindriErrors.InvalidInput.Code, result.Error.Code);
        Assert.Contains("the note", result.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_answerer.Answers);
        Assert.Empty(_h.Store.Events);
    }

    [Fact]
    public async Task A_note_of_16000_characters_is_taken()
    {
        _ = await _h.HoldLease();
        var run = await Insert(24, WorkflowRunStatus.Running);
        var note = new string('\u754C', 16_000);

        var result = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, Text: null, "yes", "owner") { Note = note });

        Assert.True(result.IsSuccess, result.IsError ? result.Error.Message : null);
        Assert.Equal(note, Assert.Single(_answerer.Answers).Note);
    }

    // why: the answer is typed into the agent's one-line input box, which a long note would break; refusing keeps the question open
    [Fact]
    public async Task A_note_to_an_agents_question_is_refused_and_nothing_is_typed()
    {
        var grant = await _h.HoldLease();
        var run = await Insert(25, WorkflowRunStatus.Running);
        var launch = LaunchId.From("LCH-00000000000000000000000000000001");
        _ = await _h.Store.Append(_h.Events.Entry(EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(run.Id, _ask, "Rerun?", [], Default: null, TimeoutAt: null, "service:workflow") { Launch = launch }, $"workflow.question:{run.Id.Value}:ask"), grant, Token);

        var result = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, "yes", Choice: null, "owner") { Note = "only the tests" });

        Assert.Equal(SindriErrors.InvalidInput.Code, result.Error.Code);
        Assert.Contains("takes no note", result.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_terminal.Sent);
        Assert.DoesNotContain(_h.Store.Events, static e => string.Equals(e.Envelope.Type, EventTypes.WorkflowAnswered, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("  ", null)]
    [InlineData("a", "b")]
    public async Task An_answer_has_exactly_one_of_text_and_choice(string? text, string? choice)
    {
        _ = await _h.HoldLease();
        var run = await Insert(3, WorkflowRunStatus.Running);

        var result = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, text, choice, "owner"));

        Assert.Equal(SindriErrors.InvalidInput.Code, result.Error.Code);
        Assert.Empty(_answerer.Answers);
        Assert.Empty(_h.Store.Events);
    }

    [Fact]
    public async Task An_unknown_run_is_not_found()
    {
        var result = await AsHuman(new AnswerQuestionRequest(WorkflowRunId.Of(_slug, 1, 7), _ask, "x", Choice: null, "owner"));

        Assert.Equal(SindriErrors.GraphRunNotFound.Code, result.Error.Code);
        Assert.Empty(_answerer.Answers);
    }

    [Theory]
    [InlineData(WorkflowRunStatus.Succeeded)]
    [InlineData(WorkflowRunStatus.Failed)]
    [InlineData(WorkflowRunStatus.Cancelled)]
    public async Task A_run_that_already_ended_is_refused(WorkflowRunStatus status)
    {
        var run = await Insert(4, status);

        var result = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, "x", Choice: null, "owner"));

        Assert.Equal(SindriErrors.GraphRunEnded.Code, result.Error.Code);
        Assert.Empty(_answerer.Answers);
    }

    [Fact]
    public async Task A_queued_run_has_no_question_yet()
    {
        var run = await Insert(5, WorkflowRunStatus.Queued);

        var result = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, "x", Choice: null, "owner"));

        Assert.Equal(SindriErrors.GraphNotWaiting.Code, result.Error.Code);
        Assert.Empty(_answerer.Answers);
    }

    [Fact]
    public async Task An_answer_the_workflow_refuses_is_returned_as_its_error_and_records_nothing()
    {
        _ = await _h.HoldLease();
        var run = await Insert(6, WorkflowRunStatus.Running);
        _answerer.Fail = SindriErrors.GraphNotWaiting.With("'ask' is not waiting for an answer");

        var result = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, "x", Choice: null, "owner"));

        Assert.Equal(SindriErrors.GraphNotWaiting.Code, result.Error.Code);
        Assert.Empty(_h.Store.Events);
    }

    [Fact]
    public async Task An_answer_without_the_lease_is_refused_before_it_is_delivered()
    {
        var run = await Insert(7, WorkflowRunStatus.Running);

        var result = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, "x", Choice: null, "owner"));

        Assert.Equal(SindriErrors.NotRunning.Code, result.Error.Code);
        Assert.Empty(_answerer.Answers);
    }

    [Fact]
    public async Task An_answer_to_the_very_question_the_caller_saw_is_delivered()
    {
        var run = await Insert(11, WorkflowRunStatus.Running);
        var asked = await Asked(run);

        var result = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, "yes", Choice: null, "owner", Ask: asked));

        Assert.True(result.IsSuccess);
        _ = Assert.Single(_answerer.Answers);
    }

    [Fact]
    public async Task An_answer_to_a_question_that_was_answered_or_replaced_since_is_refused_right_before_it_is_sent()
    {
        var run = await Insert(12, WorkflowRunStatus.Running);
        var asked = await Asked(run);

        var replaced = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, "yes", Choice: null, "owner", Ask: asked + 5));
        _ = await _h.Store.Append(_h.Events.Entry(EventTypes.WorkflowAnswered, new WorkflowAnsweredPayload(run.Id, _ask, "no", "owner"), $"workflow.answered:{run.Id.Value}:ask"), _h.Held.Current!, Token);   // why: Asked took the lease
        var answered = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, "yes", Choice: null, "owner", Ask: asked));

        Assert.Equal(("SND-HOME-018", "SND-HOME-017"), (replaced.Error.Code, answered.Error.Code));
        Assert.Empty(_answerer.Answers);
    }

    [Fact]
    public async Task A_loop_item_with_expected_ask_returns_SND_HOME_017_or_018_after_its_needs_you_row_is_gone()
    {
        var grant = await _h.HoldLease();
        var run = await Insert(13, WorkflowRunStatus.Running);
        var asked = (await _h.Store.Append(_h.Events.Entry(EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(run.Id, _ask, "Ship b?", [], Default: null, TimeoutAt: null, "service:workflow") { Item = 2, BatchWorkflow = $"{run.Id.Value}/each/1" }, $"workflow.question:{run.Id.Value}:ask:2"), grant, Token)).Value.Sequence;

        var replaced = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, "yes", Choice: null, "owner", Item: 2, Ask: asked + 5));
        _ = await _h.Store.Append(_h.Events.Entry(EventTypes.WorkflowAnswered, new WorkflowAnsweredPayload(run.Id, _ask, "no", "owner") { Item = 2 }, $"workflow.answered:{run.Id.Value}:ask:2"), grant, Token);
        var answered = await AsHuman(new AnswerQuestionRequest(run.Id, _ask, "yes", Choice: null, "owner", Item: 2, Ask: asked));

        Assert.Equal(("SND-HOME-018", "SND-HOME-017"), (replaced.Error.Code, answered.Error.Code));
        Assert.Empty(_answerer.Answers);
    }

    // The run's question in the ledger, and its version.
    private async Task<long> Asked(WorkflowRun run)
    {
        var grant = await _h.HoldLease();
        var question = new WorkflowQuestionPayload(run.Id, _ask, "Ship?", [], Default: null, TimeoutAt: null, "service:workflow");
        return (await _h.Store.Append(_h.Events.Entry(EventTypes.WorkflowQuestion, question, $"workflow.question:{run.Id.Value}:ask"), grant, Token)).Value.Sequence;
    }

    private async Task<WorkflowRun> Insert(int occurrence, WorkflowRunStatus status)
    {
        var run = new WorkflowRun(WorkflowRunId.Of(_slug, 1, occurrence), _workflow, 1, "{\"kind\":\"manual\"}", status, Outputs: null, Error: null, ItemId: null, _clock.GetUtcNow(), EndedAt: null);
        return (await _runs.Insert(run, Token)).Value;
    }
}
