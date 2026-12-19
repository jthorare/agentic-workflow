using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Triage;

namespace Aw.Sindri.Tests.InboxTriage;

/// <summary>The risk read: a risky action in any form of the word holds the question.</summary>
[Lane(TestLane.Unit)]
public sealed class TriageRulesTests
{
    [Theory]
    [InlineData("Deleting the branch, continue?")]
    [InlineData("Merging now?")]
    [InlineData("Releasing v2 today?")]
    [InlineData("Drop the table?")]
    [InlineData("Use extra usage for this run?")]
    public void A_risky_action_in_any_form_is_high(string text) => Assert.Equal(TriageRisk.High, TriageRules.RiskOf([text]));

    [Theory]
    [InlineData("Which color should the badge be?")]
    [InlineData("Rename the helper?")]
    public void A_plain_question_is_low(string text) => Assert.Equal(TriageRisk.Low, TriageRules.RiskOf([text]));

    [Theory]
    [InlineData("push")]
    [InlineData("merge")]
    [InlineData("deploy")]
    [InlineData("nuke-the-cache")]
    [InlineData("  ")]
    public void A_declared_verb_that_is_not_known_harmless_is_high_even_when_the_text_is_plain(string action) => Assert.Equal(TriageRisk.High, TriageRules.RiskOf(Ask("Which color?") with { Action = action }));

    [Theory]
    [InlineData("comment")]
    [InlineData(" Label ")]
    [InlineData("RERUN")]
    public void A_known_harmless_verb_with_a_plain_text_is_low(string action) => Assert.Equal(TriageRisk.Low, TriageRules.RiskOf(Ask("Which color?") with { Action = action }));

    [Fact]
    public void A_known_harmless_verb_does_not_hide_a_risky_text() => Assert.Equal(TriageRisk.High, TriageRules.RiskOf(Ask("Deploy to prod?") with { Action = "comment" }));

    [Fact]
    public void No_declared_verb_is_judged_on_the_text_alone() => Assert.Equal(TriageRisk.Low, TriageRules.RiskOf(Ask("Which color?")));

    [Theory]
    [InlineData("inbox-triage@1:5", true)]
    [InlineData("inbox-triage@12:100000001", true)]
    [InlineData("inbox-triage-copy@1:5", false)]
    [InlineData("morning-check@1:1", false)]
    public void The_triage_workflow_is_told_by_its_slug_alone(string run, bool expected) => Assert.Equal(expected, TriageRules.IsTriageRun(WorkflowRunId.From(run)));

    private static WorkflowQuestionPayload Ask(string text) => new(WorkflowRunId.From("morning-check@1:1"), NodeId.From("ask"), text, [], Default: null, TimeoutAt: null, "service:workflow");
}
