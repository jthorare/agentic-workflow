using Aw.Kernel.Testing;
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
}
