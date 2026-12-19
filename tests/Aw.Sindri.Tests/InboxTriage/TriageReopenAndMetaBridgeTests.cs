using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Triage;
using Aw.Sindri.Features.InboxTriage;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.InboxTriage;

/// <summary>The owner's reopen of a held question (Boards PR 7): a held row reopens, a settled row is SND-TRIAGE-002, an open one SND-TRIAGE-003, and only the owner may.</summary>
[Lane(TestLane.Unit)]
public sealed class TriageReopenAndMetaBridgeTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reopen_succeeds_on_a_held_row_and_the_view_folds_it_back_to_open()
    {
        var rig = await TriageRig.Start();
        var key = await rig.Question(await rig.AskerRun(), "Push the branch?", "yes", "no");
        using var owner = rig.Slice.Callers.Enter(A.Caller().Human().Build());

        var reopened = await Service(rig).Handle(new ReopenTriageRequest(key), Token);

        Assert.Equal(TriageState.Open, reopened.Value.State);
        var recorded = Assert.Single(rig.Slice.Store.Events, static e => e.Envelope.Type == EventTypes.TriageReopened);
        await rig.V.Apply([recorded]);
        var row = (await rig.V.Views.Get<InboxTriageRow>(Core.Views.ViewNames.InboxTriage, key, Token)).Value!;
        Assert.Equal((TriageState.Open, 2, true), (row.State, row.Attempt, row.OwnerCleared));
    }

    [Fact]
    public async Task A_reopen_queues_the_next_triage_attempt_of_that_question_and_a_refused_one_queues_nothing()
    {
        var rig = await TriageRig.Start();
        var asker = await rig.AskerRun();
        var key = await rig.Question(new WorkflowQuestionPayload(asker, TriageRig.Ask, "Push the branch?", ["yes", "no"], Default: null, TimeoutAt: null, "service:workflow") { Item = 2 });
        var scheduler = new RecordingScheduler();
        using var owner = rig.Slice.Callers.Enter(A.Caller().Human().Build());

        _ = await Service(rig, scheduler).Handle(new ReopenTriageRequest(key), Token);
        _ = await Service(rig, scheduler).Handle(new ReopenTriageRequest("question:nobody@1:1:ask"), Token);

        var (queued, attempt) = Assert.Single(scheduler.Queued);
        Assert.Equal((asker, TriageRig.Ask, 2, "Push the branch?", 2), (queued.Run, queued.Node, queued.Item, queued.Question, attempt));
    }

    [Fact]
    public async Task A_second_reopen_before_the_view_folds_the_first_adds_no_second_event()
    {
        var rig = await TriageRig.Start();
        var key = await rig.Question(await rig.AskerRun(), "Push the branch?", "yes", "no");
        using var owner = rig.Slice.Callers.Enter(A.Caller().Human().Build());

        _ = await Service(rig).Handle(new ReopenTriageRequest(key), Token);
        _ = await Service(rig).Handle(new ReopenTriageRequest(key), Token);

        _ = Assert.Single(rig.Slice.Store.Events, static e => e.Envelope.Type == EventTypes.TriageReopened);
    }

    [Fact]
    public async Task Reopen_on_a_settled_row_is_snd_triage_002_and_records_nothing()
    {
        var rig = await TriageRig.Start();
        var asker = await rig.AskerRun();
        var key = await rig.Question(asker, "Push the branch?", "yes", "no");
        await rig.V.Fold(EventTypes.WorkflowAnswered, new WorkflowAnsweredPayload(asker, TriageRig.Ask, "no", "human:ui"));
        using var owner = rig.Slice.Callers.Enter(A.Caller().Human().Build());

        var reopened = await Service(rig).Handle(new ReopenTriageRequest(key), Token);

        Assert.Equal(SindriErrors.TriageSettled.Code, reopened.Error.Code);
        Assert.Empty(rig.Slice.Store.Events);
    }

    [Fact]
    public async Task Reopen_on_an_open_row_is_snd_triage_003()
    {
        var rig = await TriageRig.Start();
        var key = await rig.Question(await rig.AskerRun(), "Which style?", "short");
        using var owner = rig.Slice.Callers.Enter(A.Caller().Human().Build());

        var reopened = await Service(rig).Handle(new ReopenTriageRequest(key), Token);

        Assert.Equal(SindriErrors.TriageNotHeld.Code, reopened.Error.Code);
    }

    [Fact]
    public async Task Reopen_of_an_unknown_key_is_snd_triage_004()
    {
        var rig = await TriageRig.Start();
        using var owner = rig.Slice.Callers.Enter(A.Caller().Human().Build());

        var reopened = await Service(rig).Handle(new ReopenTriageRequest("question:nobody@1:1:ask"), Token);

        Assert.Equal(SindriErrors.TriageNotFound.Code, reopened.Error.Code);
    }

    [Fact]
    public async Task A_session_may_not_reopen()
    {
        var rig = await TriageRig.Start();
        var key = await rig.Question(await rig.AskerRun(), "Push the branch?", "yes", "no");
        using var session = rig.Slice.Callers.Enter(A.Caller().Launched().Build());

        var reopened = await Service(rig).Handle(new ReopenTriageRequest(key), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, reopened.Error.Code);
        Assert.Empty(rig.Slice.Store.Events);
    }

    private static ReopenTriageService Service(TriageRig rig, RecordingScheduler? scheduler = null) => new(rig.Slice.Callers, rig.V.Views, rig.Slice.Held, rig.Slice.Store, rig.Slice.Events, scheduler ?? new RecordingScheduler());

    private sealed class RecordingScheduler : IInboxTriageScheduler
    {
        public List<(WorkflowQuestionPayload Question, int Attempt)> Queued { get; } = [];

        public void Schedule(WorkflowQuestionPayload question, int attempt) => Queued.Add((question, attempt));
    }
}
