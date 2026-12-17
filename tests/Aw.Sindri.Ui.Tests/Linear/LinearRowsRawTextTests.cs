using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Projects;
using Aw.Sindri.Ui.ViewModels.Linear;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>
/// Linear's text in the rows is drawn plain (#5317), as the issue sheet and the project sheet draw it: no escape sequence, control character or bidirectional mark
/// reaches an issue row, a since-you-looked row or a project row, nor the accessible names built from them.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class LinearRowsRawTextTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_issue_row_draws_its_title_state_and_assignee_plain()
    {
        var row = await IssueRow();

        Assert.Equal(("Sync fails at midnight", "In Progress", "Sam Lee"), (row.Title, row.StateName, row.AssigneeName));
    }

    [Fact]
    public async Task An_issue_rows_accessible_name_is_plain()
    {
        var row = await IssueRow();

        Assert.Equal("ENG-12, Sync fails at midnight, In Progress, Sam Lee, Urgent, running", row.Name);
    }

    [Fact]
    public async Task A_since_you_looked_row_draws_its_title_plain()
    {
        var row = await SinceRow();

        Assert.Equal("Export limits", row.Title);
    }

    [Fact]
    public async Task A_since_you_looked_rows_accessible_name_is_plain()
    {
        var row = await SinceRow();

        Assert.StartsWith("ENG-31, Export limits, assigned to you, ", row.Name, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_project_row_draws_its_name_plain()
    {
        var card = await ProjectCard();

        Assert.Equal("Checkout rewrite", card.Name);   // the row's text, its tooltip and the name cell's accessible name
    }

    [Fact]
    public async Task A_project_rows_accessible_names_are_plain()
    {
        var card = await ProjectCard();

        Assert.Equal("Checkout rewrite, In progress, at risk, 12 open issues", card.AccessibleName);
        Assert.StartsWith("Checkout rewrite, ", card.RowName, StringComparison.Ordinal);
    }

    private static async Task<LinearIssueRowViewModel> IssueRow()
    {
        var f = new LinearFixture();
        var mine = LinearFixture.Golden("mine");
        var issue = mine["rows"]![0]!;
        issue["title"] = "Sync\u001B[31m fails\u202E at midnight\u0007";
        issue["state"]!["name"] = "In\u2066 Progress\u2069";
        issue["assignee"]!["name"] = "Sam\u200F Lee\u009B1m";
        f.Mine = LinearFixture.Served(mine);
        return (await f.Shown(Token)).Mine.Rows[0];
    }

    private static async Task<LinearSinceRowViewModel> SinceRow()
    {
        var f = new LinearFixture();
        var since = GoldenFiles.Node("linear-since", "three");
        since["items"]![0]!["title"] = "Export\u202E limits\u001B[0m\u0007";
        f.Server.LinearSinceAnswer = LinearFixture.Served(since);
        return (await f.Shown(Token)).StripRows.Single(r => string.Equals(r.Key, "ENG-31", StringComparison.Ordinal));
    }

    private static Task<ProjectCardViewModel> ProjectCard() =>
        new ProjectsFixture().FirstCard(c => c["name"] = "Checkout\u202E rewrite\u001B[31m\u0007", Token);
}
