using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>
/// A Projects row's PR health (issue 5226): the served reason sits in its own column, so the row trims it and keeps it whole for the cell's tooltip and the
/// project's sheet; a project with no open PR has none; the column heads say which cell counts blocked PRs and which names a person a PR waits on.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ProjectRowHealthTests
{
    private const string Reason = "At risk: 3 of 9 PRs blocked: 2 with conflicts, 1 changes requested, 2 not checked yet";

    private readonly ProjectsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static JsonObject Truth(string? level, string? reason = null, string? waitingOn = null) => new()
    {
        ["openPrs"] = waitingOn is null
            ? new JsonArray()
            : new JsonArray(new JsonObject { ["url"] = "https://github.com/acme/api/pull/1", ["repo"] = "acme/api", ["number"] = 1, ["title"] = "One", ["state"] = "waiting", ["decidedAt"] = null, ["waitingOn"] = waitingOn }),
        ["openItems"] = 0,
        ["doneItems"] = 0,
        ["totalItems"] = 0,
        ["runningAgents"] = 0,
        ["health"] = level is null ? null : new JsonObject { ["level"] = level, ["reason"] = reason },
    };

    private Task<ProjectCardViewModel> Row(JsonObject truth, string? name = null) => _f.FirstCard(
        card =>
        {
            card["truth"] = truth;
            if (name is not null)
            {
                card["name"] = name;
            }
        },
        Token);

    [Fact]
    public async Task The_health_cell_keeps_the_whole_served_reason_for_its_tooltip()
    {
        var row = await Row(Truth("atRisk", Reason));

        Assert.Equal((Reason, Reason, true, true), (row.HealthReason, row.HealthTip, row.HasHealth, row.IsAtRisk));
    }

    [Fact]
    public async Task A_long_name_changes_nothing_of_the_health_cell()
    {
        var name = new string('n', 240);

        var row = await Row(Truth("atRisk", Reason), name);

        Assert.Equal((name, Reason, Reason), (row.Name, row.HealthReason, row.HealthTip));
        Assert.StartsWith(name + ", " + Reason, row.RowName, StringComparison.Ordinal);   // a screen reader hears the whole reason
    }

    [Fact]
    public async Task A_project_with_no_open_PR_has_no_health_no_tooltip_and_no_PR_glyph()
    {
        var row = await Row(Truth(level: null));

        Assert.Equal((false, string.Empty, null), (row.HasHealth, row.HealthReason, row.HealthTip));
        Assert.Empty(row.Prs);
        Assert.Equal(string.Empty, row.BlockedOnCell);
    }

    [Fact]
    public async Task A_project_from_a_server_without_truth_has_no_health_and_no_tooltip()
    {
        var card = await _f.FirstCard(c => c["truth"] = null, Token);

        Assert.Equal((false, null), (card.HasHealth, card.HealthTip));
    }

    [Fact]
    public async Task The_target_and_its_passed_word_do_not_depend_on_the_health()
    {
        var row = await _f.FirstCard(
            card =>
            {
                card["truth"] = Truth("offTrack", Reason);
                card["target"] = "2025-12-30";   // the fixture's clock is 2026-01-01
            },
            Token);

        Assert.Equal(("Dec 30 passed", true, Reason), (row.TargetText, row.TargetPassed, row.HealthTip));
    }

    [Fact]
    public async Task Blocked_PRs_are_the_health_cell_and_the_person_a_PR_waits_on_is_the_Waiting_on_cell()
    {
        var row = await Row(Truth("atRisk", Reason, waitingOn: "alice, bob"));
        var page = _f.Page();

        Assert.Equal(("PR health", "PRs", "Waiting on"), (page.ColumnHealth, page.ColumnPrs, page.ColumnBlockedOn));
        Assert.Equal((Reason, "alice"), (row.HealthReason, row.BlockedOnCell));
        Assert.DoesNotContain("alice", row.HealthReason, StringComparison.Ordinal);
        Assert.DoesNotContain("blocked", row.BlockedOnCell, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_sheet_shows_the_whole_reason_as_a_line()
    {
        var f = new ProjectSheetFixture();
        f.Serve(ProjectSheetFixture.Attached, card => card["truth"] = Truth("atRisk", Reason));

        var sheet = await f.Opened(ProjectSheetFixture.Attached, Token);

        Assert.Equal(Reason, sheet.PrHealthText);
    }

    [Fact]
    public async Task The_sheet_of_a_project_with_no_open_PR_has_no_health_line()
    {
        var f = new ProjectSheetFixture();

        var sheet = await f.Opened(ProjectSheetFixture.Attached, Token);   // the golden's truth has health null

        Assert.Null(sheet.PrHealthText);
    }
}
