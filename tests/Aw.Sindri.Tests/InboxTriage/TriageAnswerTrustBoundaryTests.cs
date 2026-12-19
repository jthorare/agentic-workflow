using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Triage;

namespace Aw.Sindri.Tests.InboxTriage;

/// <summary>
/// Who may answer for the owner (Boards PR 7, REQ-11): only a live run of the 'inbox-triage' workflow whose active revision the owner activated. It answers a low-risk question and holds a high-risk one.
/// Every other run gets SND-AUTH-002 and the question stays open.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class TriageAnswerTrustBoundaryTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_owner_activated_triage_run_answers_a_low_risk_question()
    {
        var rig = await TriageRig.Start();
        await rig.Activate();
        var key = await rig.Question(await rig.AskerRun(), "Which summary style do you want?", "short", "long");

        var done = await rig.Port().Answer(await rig.TriageRun(), new TriageAnswerAsk(key, Text: null, "short"), Token);

        Assert.Equal((TriageOutcome.Answered, TriageRisk.Low, "short"), (done.Value.Outcome, done.Value.Risk, done.Value.Answer));
        var given = Assert.Single(rig.Answerer.Answers);
        Assert.Equal(("service:inbox-triage", "short"), (given.By, given.Choice));
    }

    [Theory]
    [InlineData("Push the fix branch to origin?")]
    [InlineData("Merge #42 now?")]
    [InlineData("Deploy to prod?")]
    [InlineData("Delete the old worktrees?")]
    [InlineData("Turn on extra usage for this run?")]
    public async Task The_triage_run_holds_a_high_risk_question_and_answers_nothing(string text)
    {
        var rig = await TriageRig.Start();
        await rig.Activate();
        var key = await rig.Question(await rig.AskerRun(), text, "yes", "no");

        var done = await rig.Port().Answer(await rig.TriageRun(), new TriageAnswerAsk(key, Text: null, "yes"), Token);

        Assert.Equal((TriageOutcome.Held, TriageRisk.High, null), (done.Value.Outcome, done.Value.Risk, done.Value.Answer));
        Assert.Empty(rig.Answerer.Answers);
    }

    [Fact]
    public async Task A_choice_that_names_a_risky_action_holds_a_question_that_does_not()
    {
        var rig = await TriageRig.Start();
        await rig.Activate();
        var key = await rig.Question(await rig.AskerRun(), "What next?", "wait", "merge it");

        var done = await rig.Port().Answer(await rig.TriageRun(), new TriageAnswerAsk(key, Text: null, "wait"), Token);

        Assert.Equal(TriageOutcome.Held, done.Value.Outcome);
        Assert.Empty(rig.Answerer.Answers);
    }

    [Fact]
    public async Task A_high_risk_question_stays_held_even_when_a_reopen_event_names_it()
    {
        var rig = await TriageRig.Start();
        await rig.Activate();
        var key = await rig.Question(await rig.AskerRun(), "Push the fix branch to origin?", "yes", "no");
        await rig.V.Fold(EventTypes.TriageReopened, new TriageReopened(key));

        var done = await rig.Port().Answer(await rig.TriageRun(), new TriageAnswerAsk(key, Text: null, "no"), Token);

        Assert.Equal((TriageOutcome.Held, TriageRisk.High, null), (done.Value.Outcome, done.Value.Risk, done.Value.Answer));
        Assert.Empty(rig.Answerer.Answers);
    }

    [Fact]
    public async Task A_question_whose_node_declares_an_unknown_verb_is_held()
    {
        var rig = await TriageRig.Start();
        await rig.Activate();
        var key = await rig.Question(new WorkflowQuestionPayload(await rig.AskerRun(), TriageRig.Ask, "Which style?", ["short", "long"], Default: null, TimeoutAt: null, "service:workflow") { Action = "nuke-the-cache" });

        var done = await rig.Port().Answer(await rig.TriageRun(), new TriageAnswerAsk(key, Text: null, "short"), Token);

        Assert.Equal(TriageOutcome.Held, done.Value.Outcome);
        Assert.Empty(rig.Answerer.Answers);
    }

    [Fact]
    public async Task A_session_activation_on_the_second_page_of_the_scan_still_beats_the_owners_on_the_first()
    {
        var rig = await TriageRig.Start();
        await rig.Activate();
        await rig.ActivateOthers(450);
        await rig.Activate(by: "session:abc", revision: 1);
        await rig.ActivateOthers(30);

        await Refuses(rig);
    }

    [Fact]
    public async Task The_triage_run_refuses_a_question_that_a_triage_run_asked()
    {
        var rig = await TriageRig.Start();
        await rig.Activate();
        var key = await rig.Question(await rig.TriageRun(), "Which style?", "short", "long");

        var done = await rig.Port().Answer(await rig.TriageRun(), new TriageAnswerAsk(key, Text: null, "short"), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, done.Error.Code);
        Assert.Empty(rig.Answerer.Answers);
    }

    [Theory]
    [InlineData("service:setup")]
    [InlineData("session:launch:LCH-00000000000000000000000000000001")]
    public async Task A_revision_somebody_else_activated_is_refused(string by)
    {
        var rig = await TriageRig.Start();
        await rig.Activate(by);

        await Refuses(rig);
    }

    [Fact]
    public async Task A_draft_nobody_activated_is_refused() => await Refuses(await TriageRig.Start());

    [Fact]
    public async Task The_newest_activation_counts_not_an_older_one_by_the_owner()
    {
        var rig = await TriageRig.Start();
        await rig.Activate();
        await rig.Activate("session:launch:LCH-00000000000000000000000000000001");

        await Refuses(rig);
    }

    [Fact]
    public async Task A_workflow_with_another_slug_is_refused_even_when_the_owner_activated_it()
    {
        var rig = await TriageRig.Start(slug: "sneaky-triage");
        await rig.Activate();

        await Refuses(rig);
    }

    [Fact]
    public async Task A_test_run_is_refused()
    {
        var rig = await TriageRig.Start();
        await rig.Activate();
        var key = await rig.Question(await rig.AskerRun(), "Which style?", "short");

        var done = await rig.Port().Answer(await rig.TriageRun(WorkflowRunMode.Test), new TriageAnswerAsk(key, Text: null, "short"), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, done.Error.Code);
        Assert.Empty(rig.Answerer.Answers);
    }

    [Fact]
    public async Task An_answered_question_is_not_answered_twice()
    {
        var rig = await TriageRig.Start();
        await rig.Activate();
        var asker = await rig.AskerRun();
        var key = await rig.Question(asker, "Which style?", "short");
        var triage = await rig.TriageRun();
        _ = (await rig.Port().Answer(triage, new TriageAnswerAsk(key, Text: null, "short"), Token)).Value;
        await rig.V.Fold(EventTypes.WorkflowAnswered, new WorkflowAnsweredPayload(asker, TriageRig.Ask, "short", "service:inbox-triage"));

        var again = await rig.Port().Answer(triage, new TriageAnswerAsk(key, Text: null, "short"), Token);

        Assert.Equal(SindriErrors.TriageSettled.Code, again.Error.Code);
        _ = Assert.Single(rig.Answerer.Answers);
    }

    [Fact]
    public async Task An_unknown_key_is_not_found()
    {
        var rig = await TriageRig.Start();
        await rig.Activate();

        var done = await rig.Port().Answer(await rig.TriageRun(), new TriageAnswerAsk("question:nobody@1:1:ask", Text: "x", Choice: null), Token);

        Assert.Equal(SindriErrors.TriageNotFound.Code, done.Error.Code);
    }

    private static async Task Refuses(TriageRig rig)
    {
        var key = await rig.Question(await rig.AskerRun(), "Which style?", "short");

        var done = await rig.Port().Answer(await rig.TriageRun(), new TriageAnswerAsk(key, Text: null, "short"), Token);

        Assert.Equal(SindriErrors.AuthRefused.Code, done.Error.Code);
        Assert.Empty(rig.Answerer.Answers);
    }
}
