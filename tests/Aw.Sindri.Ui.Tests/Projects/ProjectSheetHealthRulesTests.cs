using System.Text.Json.Nodes;
using Aw.Kernel.Testing;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>The peek lists the fixed health rules and marks the one that matched (issue 3168).</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectSheetHealthRulesTests
{
    private readonly ProjectSheetFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Action<JsonObject> Health(string? level) => card =>
        card["truth"]!.AsObject()["health"] = level is null ? null : new JsonObject { ["level"] = level, ["reason"] = "At risk: 1 of 2 PRs red" };   // why: the golden card carries a truth

    [Fact]
    public async Task The_sheet_lists_every_rule_the_server_serves_in_its_order()
    {
        _f.Serve(ProjectSheetFixture.Attached, Health("atRisk"));

        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);

        Assert.Equal(5, sheet.HealthRules.Count);
        Assert.StartsWith("A PR is blocked when", sheet.HealthRules[0].Text, StringComparison.Ordinal);
        Assert.StartsWith("Off track:", sheet.HealthRules[1].Text, StringComparison.Ordinal);
        Assert.StartsWith("On track:", sheet.HealthRules[4].Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("offTrack", 1)]
    [InlineData("atRisk", 2)]
    [InlineData("unknown", 3)]
    [InlineData("onTrack", 4)]
    public async Task Only_the_rule_of_the_projects_level_is_marked(string level, int matched)
    {
        _f.Serve(ProjectSheetFixture.Attached, Health(level));

        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);

        Assert.Equal([matched], sheet.HealthRules.Select(static (r, i) => (r, i)).Where(static x => x.r.IsMatched).Select(static x => x.i));
    }

    [Fact]
    public async Task A_project_with_no_health_marks_no_rule()
    {
        _f.Serve(ProjectSheetFixture.Attached, Health(level: null));

        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);

        Assert.NotEmpty(sheet.HealthRules);
        Assert.DoesNotContain(sheet.HealthRules, static r => r.IsMatched);
    }

    [Fact]
    public async Task A_server_that_serves_no_rules_leaves_the_list_empty()
    {
        _f.Serve(ProjectSheetFixture.Attached, Health("atRisk"), answer: one => one.Remove("healthRules"));

        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);

        Assert.Empty(sheet.HealthRules);
    }
}
