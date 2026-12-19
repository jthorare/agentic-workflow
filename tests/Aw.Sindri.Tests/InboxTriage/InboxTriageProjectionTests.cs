using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Triage;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Tests.InboxTriage;

/// <summary>The 'inbox-triage' view (views.db 0021): a low-risk question is open, a high-risk one is held, an answer settles it and only a held row reopens.</summary>
[Lane(TestLane.Unit)]
public sealed class InboxTriageProjectionTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_low_risk_question_is_open_and_a_high_risk_one_is_held()
    {
        var rig = await TriageRig.Start();
        var low = await rig.Question(await rig.AskerRun(), "Which style?", "short", "long");
        var high = await rig.Question(await rig.AskerRun(), "Push the branch?", "yes", "no");

        Assert.Equal((TriageState.Open, TriageRisk.Low), Shape(await Row(rig, low)));
        Assert.Equal((TriageState.Held, TriageRisk.High), Shape(await Row(rig, high)));
    }

    [Fact]
    public async Task A_declared_unknown_verb_holds_a_question_with_a_plain_text()
    {
        var rig = await TriageRig.Start();
        var asker = await rig.AskerRun();

        var key = await rig.Question(new WorkflowQuestionPayload(asker, TriageRig.Ask, "Which style?", [], Default: null, TimeoutAt: null, "service:workflow") { Action = "nuke-the-cache" });

        Assert.Equal((TriageState.Held, TriageRisk.High), Shape(await Row(rig, key)));
    }

    [Fact]
    public async Task An_answer_settles_the_row_whoever_gave_it()
    {
        var rig = await TriageRig.Start();
        var asker = await rig.AskerRun();
        var key = await rig.Question(asker, "Push the branch?", "yes", "no");

        await rig.V.Fold(EventTypes.WorkflowAnswered, new WorkflowAnsweredPayload(asker, TriageRig.Ask, "no", "human:ui"));

        var row = await Row(rig, key);
        Assert.Equal((TriageState.Settled, "human:ui"), (row.State, row.AnsweredBy));
    }

    [Fact]
    public async Task A_reopen_puts_a_held_low_risk_row_back_to_open_and_leaves_a_settled_row_alone()
    {
        var rig = await TriageRig.Start();
        var held = await rig.HeldLowRisk(await rig.AskerRun());
        var other = await rig.AskerRun();
        var settled = await rig.Question(other, "Merge it?", "yes", "no");
        await rig.V.Fold(EventTypes.WorkflowAnswered, new WorkflowAnsweredPayload(other, TriageRig.Ask, "no", "human:ui"));

        await rig.V.Fold(EventTypes.TriageReopened, new TriageReopened(held));
        await rig.V.Fold(EventTypes.TriageReopened, new TriageReopened(settled));

        Assert.Equal(TriageState.Open, (await Row(rig, held)).State);
        Assert.Equal(TriageState.Settled, (await Row(rig, settled)).State);
    }

    [Fact]
    public async Task A_reopen_counts_one_more_attempt_and_a_repeat_after_it_changes_nothing()
    {
        var rig = await TriageRig.Start();
        var key = await rig.HeldLowRisk(await rig.AskerRun());

        await rig.V.Fold(EventTypes.TriageReopened, new TriageReopened(key));
        await rig.V.Fold(EventTypes.TriageReopened, new TriageReopened(key));

        var row = await Row(rig, key);
        Assert.Equal((TriageState.Open, 2), (row.State, row.Attempt));
    }

    [Fact]
    public async Task A_reopen_event_never_frees_a_high_risk_row()
    {
        var rig = await TriageRig.Start();
        var key = await rig.Question(await rig.AskerRun(), "Push the branch?", "yes", "no");

        await rig.V.Fold(EventTypes.TriageReopened, new TriageReopened(key));

        var row = await Row(rig, key);
        Assert.Equal((TriageState.Held, TriageRisk.High, 1), (row.State, row.Risk, row.Attempt));
    }

    [Fact]
    public async Task A_reopen_of_a_question_the_view_does_not_hold_is_skipped()
    {
        var rig = await TriageRig.Start();

        await rig.V.Fold(EventTypes.TriageReopened, new TriageReopened("question:nobody@1:1:ask"));

        Assert.Null((await rig.V.Views.Get<InboxTriageRow>(ViewNames.InboxTriage, "question:nobody@1:1:ask", Token)).Value);
    }

    private static (TriageState, TriageRisk) Shape(InboxTriageRow row) => (row.State, row.Risk);

    // why: the tests read rows they wrote
    private static async Task<InboxTriageRow> Row(TriageRig rig, string key) => (await rig.V.Views.Get<InboxTriageRow>(ViewNames.InboxTriage, key, Token)).Value!;
}
