using Aw.Kernel.Testing;
using Aw.Sindri.Core.Projects.Truth;

namespace Aw.Sindri.Tests.Projects;

/// <summary>The fixed rules behind a project's derived health, as the peek lists them (issue 3168).</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectHealthRulesTests
{
    [Fact]
    public void The_rules_define_a_blocked_PR_first_then_each_level_worst_to_best()
    {
        ProjectTruthLevel?[] levels = [null, ProjectTruthLevel.OffTrack, ProjectTruthLevel.AtRisk, ProjectTruthLevel.Unknown, ProjectTruthLevel.OnTrack];

        Assert.Equal(levels, ProjectHealthRules.All.Select(static r => r.Level));
    }

    [Fact]
    public void Every_rule_has_words_and_names_its_threshold_in_product_terms()
    {
        Assert.All(ProjectHealthRules.All, static r => Assert.False(string.IsNullOrWhiteSpace(r.Text)));
        Assert.Contains("CI is red", ProjectHealthRules.All[0].Text, StringComparison.Ordinal);
        Assert.Contains("half", ProjectHealthRules.All[1].Text, StringComparison.Ordinal);
    }
}
