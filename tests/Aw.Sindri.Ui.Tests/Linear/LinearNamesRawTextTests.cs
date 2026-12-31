using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Linear;
using Aw.Sindri.Ui.ViewModels.Linear;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>Linear's names outside the rows' titles are drawn plain too (#5317): the catch-up row's chips and changes, the filters, the pickers, the edit form's words and the team boxes.</summary>
[Lane(TestLane.Unit)]
public sealed class LinearNamesRawTextTests
{
    private readonly LinearFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static JsonObject Change(string kind, string key, string? from, string? to) => new()
    {
        ["kind"] = kind,
        ["key"] = key,
        ["title"] = "Retry budget",
        ["actor"] = new JsonObject { ["id"] = "00000000-0000-4000-8000-0000000000a2", ["name"] = "Sam\u202E Lee\u0007" },
        ["at"] = "2025-12-31T23:00:00Z",
        ["from"] = from,
        ["to"] = to,
    };

    private async Task<LinearSinceRowViewModel> RowOf(params JsonObject[] changes)
    {
        _f.Server.LinearSinceAnswer = LinearFixture.Served(new JsonObject { ["marker"] = "lin_08de48c5e9b68800", ["count"] = changes.Length, ["items"] = new JsonArray([.. changes]) });
        return Assert.Single((await _f.Shown(Token)).StripRows);
    }

    [Fact]
    public async Task A_moves_states_and_its_actor_are_plain_in_the_chip_and_the_accessible_name()
    {
        var row = await RowOf(Change("state", "ZZZ-1", "To\u202Edo", "In\u2066 Progress\u2069"));

        Assert.Equal("Todo → In Progress", row.StateChip);
        Assert.StartsWith("ZZZ-1, Retry budget, moved from Todo to In Progress by Sam Lee, ", row.Name, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_move_away_and_back_shows_its_one_state_plain()
    {
        var back = Change("state", "ZZZ-1", "Done", "To\u202Edo");
        back["at"] = "2025-12-31T23:30:00Z";

        var row = await RowOf(Change("state", "ZZZ-1", "To\u202Edo", "Done"), back);

        Assert.Equal("Todo", row.StateChip);
    }

    [Fact]
    public async Task A_mentions_author_is_plain_on_the_second_line()
    {
        var row = await RowOf(Change("mentioned", "ZZZ-1", from: null, to: null));

        Assert.Equal("ZZZ-1 · Sam Lee mentioned you", row.Detail);
    }

    [Fact]
    public async Task The_chips_taken_from_the_list_are_plain()
    {
        var mine = LinearFixture.Golden("mine");
        var issue = mine["rows"]![0]!;
        issue["state"]!["name"] = "In\u202E Progress";
        issue["project"]!["name"] = "Sync\u202E worker";
        issue["assignee"]!["name"] = "\u202EJoi Example";
        _f.Mine = LinearFixture.Served(mine);

        var row = await RowOf(Change("mentioned", "ENG-12", from: null, to: null));

        Assert.Equal(("In Progress", "Sync worker", "JE"), (row.StateChip, row.Project, row.Initials));
    }

    [Fact]
    public void A_filters_choices_are_drawn_plain_and_sorted_by_the_served_name()
    {
        var filter = new LinearFilterViewModel("label");

        filter.Offer("1", "\u202Eapi");
        filter.Offer("2", "bug");

        Assert.Equal(["bug", "api"], filter.Choices.Skip(1).Select(c => c.Text), StringComparer.Ordinal);   // the served name starts with U+202E, after every letter
    }

    [Fact]
    public void A_pickers_entry_is_plain() =>
        Assert.Equal("In Progress", new LinearChoiceViewModel(JsonValue.Create("1"), "In\u202E Progress\u0007").Name);

    [Fact]
    public void The_project_on_the_edit_form_is_plain()
    {
        var field = new LinearEditFieldViewModel("projectId", "Project", LinearEditKind.Fixed);

        field.ShowFixed("Sync\u202E worker");

        Assert.Equal(("Sync worker", "Project: Sync worker"), (field.Value, field.Name));
    }

    [Fact]
    public void A_text_fields_words_are_plain_while_its_box_keeps_the_text_as_linear_holds_it()
    {
        const string Served = "Sync\u202E fails\nat midnight";
        var field = new LinearEditFieldViewModel("title", "Title", LinearEditKind.Text);

        field.Load(JsonValue.Create(Served), keepEdit: false);

        Assert.Equal(("Title: Sync fails\nat midnight", Served, false), (field.Name, field.Text, field.IsChanged));
        Assert.Equal("Sync fails\nat midnight", field.Describe(JsonValue.Create(Served)));   // what a conflict row says
    }

    [Fact]
    public void A_team_box_is_plain()
    {
        var team = new LinearTeamTickViewModel(new LinearTeam("00000000-0000-4000-8000-0000000000e1", "ENG", "Engi\u202Eneering"), static () => { });

        Assert.Equal(("Engineering", "Engineering ENG"), (team.Name, team.AutomationName));
    }
}
