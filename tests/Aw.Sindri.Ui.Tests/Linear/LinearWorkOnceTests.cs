using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Linear;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>Issue 3094: an issue the open since-you-looked card shows is not listed again under it, and J and K walk the card's rows before the list's.</summary>
[Lane(TestLane.Unit)]
public sealed class LinearWorkOnceTests
{
    private readonly LinearFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static string[] Listed(LinearWorkViewModel work) => [.. work.Mine.ShownRows.Concat(work.Teams.ShownRows).Select(r => r.Key)];

    // the fixture's five issues, whatever the page draws of them
    private static string[] Whole(LinearWorkViewModel work) => [.. work.Mine.Rows.Concat(work.Teams.Rows).Select(r => r.Key)];

    private static string[] UnderTheCard(LinearWorkViewModel work) => [.. Whole(work).Except(["ENG-12", "ENG-31"], StringComparer.Ordinal)];

    [Fact]
    public async Task An_issue_the_open_card_shows_is_not_listed_again()
    {
        var work = await _f.Shown(Token);

        Assert.Equal(3, Listed(work).Length);
        Assert.Equal(UnderTheCard(work), Listed(work), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_folded_card_leaves_the_whole_list_and_opening_it_takes_its_issues_out_again()
    {
        var work = await _f.Shown(Token);

        await work.ToggleStrip();
        var folded = Listed(work);
        await work.ToggleStrip();

        Assert.Equal(5, folded.Length);
        Assert.Equal(Whole(work), folded, StringComparer.Ordinal);
        Assert.Equal(UnderTheCard(work), Listed(work), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Mark_all_seen_brings_the_whole_list_back()
    {
        var work = await _f.Shown(Token);

        await work.MarkAllSeen();

        Assert.Equal(5, Listed(work).Length);
        Assert.Equal(Whole(work), Listed(work), StringComparer.Ordinal);
    }

    [Fact]
    public async Task J_walks_the_cards_rows_and_then_the_list()
    {
        var work = await _f.Shown(Token);
        var walked = new List<string?>();

        for (var i = 0; i < 3; i++)
        {
            work.Move(1);
            walked.Add(work.SelectedKey);
        }

        Assert.Equal(["ENG-31", "ENG-12", UnderTheCard(work)[0]], walked);
    }

    // the card holds these issues, newest first
    private void Card(params string[] keys)
    {
        var items = new JsonArray([.. keys.Select(static (key, i) => new JsonObject
        {
            ["kind"] = "assigned",
            ["key"] = key,
            ["title"] = "News on " + key,
            ["actor"] = null,
            ["at"] = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"2025-12-31T23:{59 - i:00}:00Z"),
            ["from"] = null,
            ["to"] = null,
        })]);
        _f.Server.LinearSinceAnswer = LinearFixture.Served(new JsonObject { ["marker"] = "lin_08de48c5e9b68800", ["count"] = keys.Length, ["items"] = items });
    }

    // the golden's first row under each key, as one page of "mine"
    private static RouteAnswer Page(string? next, int total, params string[] keys)
    {
        var page = LinearFixture.Golden("mine");
        var like = page["rows"]![0]!;
        page["rows"] = new JsonArray([.. keys.Select(key =>
        {
            var row = like.DeepClone();
            row["key"] = key;
            return row;
        })]);
        (page["next"], page["total"]) = (next, total);
        return LinearFixture.Served(page);
    }

    [Fact]
    public async Task Show_more_focuses_the_first_new_row_and_on_a_last_page_the_card_row_that_has_them_all()
    {
        _f.Server.LinearIssuesFor = query => query.Group == "teams" ? LinearFixture.Nothing("teams")
            : query.After switch
            {
                null => Page("p2", 4, "ENG-1"),
                "p2" => Page("p3", 4, "ENG-77", "ENG-78"),
                _ => Page(next: null, 4, "ENG-79"),
            };
        Card("ENG-77", "ENG-79");
        var work = await _f.Shown(Token);
        var asked = new List<(string, bool)>();
        work.FocusRequested += (_, e) => asked.Add((e.ItemId, e.KeepPlace));

        await work.ShowMore();
        await work.ShowMore();

        Assert.Equal([("ENG-78", false), ("ENG-79", true)], asked);
        Assert.Equal("PR #2071 waiting on you", work.StripRows.Single(static r => r.Key == "ENG-77").PrText);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_selection_the_page_no_longer_draws_is_dropped(bool fold)
    {
        Card("ENG-99");
        var work = await _f.Shown(Token);
        work.Move(1);
        Assert.Equal("ENG-99", work.SelectedKey);

        await (fold ? work.ToggleStrip() : work.MarkAllSeen());

        Assert.Null(work.SelectedKey);
        Assert.False(work.OpenSelected());
    }

    [Fact]
    public async Task The_cards_row_keeps_the_pull_request_and_the_run_the_list_row_had()
    {
        var work = await _f.Shown(Token);

        var row = work.StripRows.Single(static r => r.Key == "ENG-12");

        Assert.Equal(("PR #2071 waiting on you", "running"), (row.PrText, row.RunState));
    }

    [Fact]
    public async Task Show_all_takes_more_issues_out_of_the_list_and_Show_fewer_brings_them_back()
    {
        string[] keys = ["ENG-1", "ENG-2", "ENG-3", "ENG-4", "ENG-5", "ENG-6"];
        _f.Server.LinearIssuesFor = query => query.Group == "teams" ? LinearFixture.Nothing("teams") : Page(next: null, 6, keys);
        Card(keys);
        var work = await _f.Shown(Token);
        var group = Assert.Single(work.StripGroups);
        Assert.Equal(["ENG-6"], Listed(work), StringComparer.Ordinal);

        group.Toggle();
        Assert.Empty(Listed(work));
        group.Toggle();

        Assert.Equal(["ENG-6"], Listed(work), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Show_fewer_drops_a_selection_the_folded_group_no_longer_draws()
    {
        Card("ENG-1", "ENG-2", "ENG-3", "ENG-4", "ENG-5", "ENG-99");
        var work = await _f.Shown(Token);
        var group = Assert.Single(work.StripGroups);
        group.Toggle();
        for (var i = 0; i < 6; i++)
        {
            work.Move(1);
        }

        Assert.Equal("ENG-99", work.SelectedKey);

        group.Toggle();

        Assert.Null(work.SelectedKey);
        Assert.False(work.OpenSelected());
    }

    [Fact]
    public async Task A_group_says_how_many_of_its_rows_are_above()
    {
        var work = await _f.Shown(Token);

        Assert.Equal((true, "2 more above, under Since you last looked"), (work.Mine.HasAbove, work.Mine.AboveText));
        Assert.False(work.Teams.HasAbove);

        await work.MarkAllSeen();

        Assert.False(work.Mine.HasAbove);
    }
}
