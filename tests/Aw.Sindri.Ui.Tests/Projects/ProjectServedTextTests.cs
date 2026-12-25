using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>
/// The Projects page and the project sheet draw served text plain (#5376): the health reason, the reviewer a project waits on, a link's label, a state or health this build
/// doesn't know, a target that isn't a date, the freshness line and a refused write's words.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ProjectServedTextTests
{
    private readonly ProjectSheetFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_rows_health_reason_is_drawn_plain()
    {
        var card = await Row(c => c["truth"]!["health"] = new JsonObject { ["level"] = "atRisk", ["reason"] = "1 PR\u202E waits\u001B[31m\u0007" });

        Assert.Equal("1 PR waits", card.HealthReason);
        Assert.Contains("1 PR waits", card.RowName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_reviewer_a_project_waits_on_is_drawn_plain()
    {
        var card = await Row(c => c["truth"]!["openPrs"] = new JsonArray(new JsonObject
        {
            ["url"] = "https://github.com/acme/api/pull/1",
            ["repo"] = "acme/api",
            ["number"] = 1,
            ["title"] = "A PR",
            ["state"] = "waiting",
            ["decidedAt"] = null,
            ["waitingOn"] = "sam\u202E-lee\u001B[31m, kim",
            ["waitsOnYou"] = false,
        }));

        Assert.Equal("sam-lee", card.BlockedOnText);
    }

    [Fact]
    public async Task A_state_this_build_does_not_know_is_drawn_plain()
    {
        var list = ProjectsFixture.Golden("mixed");
        list["projects"]![0]!["state"] = "\u202Eon hold\u001B[0m";
        _f.Projects.Serve(list);

        var page = await _f.Projects.Shown(Token);

        var card = page.Groups.SelectMany(g => g.Cards).Single(c => string.Equals(c.Name, "Checkout rewrite", StringComparison.Ordinal));
        Assert.Equal("On hold", card.StateWord);
    }

    [Fact]
    public async Task A_health_level_this_build_does_not_know_heads_its_group_plain()
    {
        var list = ProjectsFixture.Golden("mixed");
        list["projects"]![0]!["truth"]!["health"] = new JsonObject { ["level"] = "st\u202Ealled\u0007", ["reason"] = "quiet" };
        _f.Projects.Serve(list);

        var page = await _f.Projects.Shown(Token, ProjectGrouping.Health);

        Assert.Equal("Stalled", page.Groups[0].Heading);
    }

    [Fact]
    public async Task A_target_that_is_not_a_date_is_drawn_plain_on_the_row()
    {
        var card = await Row(c => c["target"] = "Q3\u202E 2026\u001B[31m");

        Assert.Equal("Q3 2026", card.TargetText);
        Assert.Contains("Target Q3 2026", card.FooterText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_target_that_is_not_a_date_is_drawn_plain_on_the_sheet()
    {
        _f.Serve(ProjectSheetFixture.Attached, c => c["target"] = "Q3\u202E 2026\u001B[31m");

        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);

        Assert.Equal("Target Q3 2026", sheet.TargetText);
    }

    [Fact]
    public async Task A_links_label_is_drawn_plain()
    {
        _f.Serve(ProjectSheetFixture.Attached, c => c["links"] = new JsonArray(new JsonObject { ["label"] = "Design\u001B[31m doc\u202E", ["url"] = "https://example.com/d" }));

        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);

        Assert.Equal("Design doc", Assert.Single(sheet.Links).Text);
    }

    [Fact]
    public async Task The_freshness_line_is_drawn_plain()
    {
        var list = ProjectsFixture.Golden("mixed");
        list["freshness"]![0]!["text"] = "synced\u202E 14 min ago\u001B]0;";
        _f.Projects.Serve(list);

        var page = await _f.Projects.Shown(Token);

        Assert.StartsWith("Linear projects synced 14 min ago · Linear issues ", page.Freshness, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refused_writes_words_are_drawn_plain()
    {
        _f.Server.ProjectWriteAnswer = RouteAnswer.Problem(HttpStatusCode.BadRequest, "SND-PROJECT-004", "\u001B[31mlinks:\u202E too many\u0007");
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();
        sheet.EditTarget = "2026-02-01";

        await sheet.Save(Token);

        Assert.Equal("Couldn't save. links: too many · SND-PROJECT-004", sheet.SaveError);
    }

    [Fact]
    public async Task The_sheets_read_only_notes_are_drawn_plain()
    {
        _f.Serve(ProjectSheetFixture.Attached, c => c["notes"] = "ship\u202E Friday\u001B[31m\nthen rest");

        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);

        Assert.Equal("ship Friday\nthen rest", sheet.Notes);
    }

    private Task<ProjectCardViewModel> Row(Action<JsonNode> edit) => _f.Projects.FirstCard(edit, Token);
}
