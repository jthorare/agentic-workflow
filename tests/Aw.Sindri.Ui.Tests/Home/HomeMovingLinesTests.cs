using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Home;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Home;

namespace Aw.Sindri.Ui.Tests.Home;

/// <summary>What Moving's head says, and the lines it shows: up to 8, oldest start first, then "Show all N in Agents" (home spec §6.2; issue 7234).</summary>
[Lane(TestLane.Unit)]
public sealed class HomeMovingLinesTests
{
    private static HomeRowView Line(int number, string waitsOn = "agent") =>
        HomePages.Row(string.Create(CultureInfo.InvariantCulture, $"m{number}")) with { Group = "moving", WaitsOn = waitsOn, Since = HomePages.Now.AddMinutes(number - 60) };

    private static HomeRowView[] Lines(int count) => [.. Enumerable.Range(1, count).Select(static n => Line(n))];

    private static HomeRowsViewModel Shown(params HomeRowView[] rows)
    {
        var home = new HomeRowsViewModel();
        home.Show([HomePages.Of(rows)], HomePages.Now);
        return home;
    }

    private static string[] Titles(HomeRowsViewModel home) => [.. home.Groups[^1].Rows.Select(static r => r.Title)];

    [Fact]
    public void The_folded_head_says_what_moves_and_the_open_one_is_just_Moving()
    {
        var home = Shown(Line(1), Line(2), Line(3), Line(4), Line(5, "CI"), Line(6, "CI"));

        Assert.Equal("Moving: 4 agents, 2 CI runs", home.Groups[^1].Heading);
        home.MovingExpanded = true;
        Assert.Equal("Moving", home.Groups[^1].Heading);
    }

    [Fact]
    public void One_of_a_kind_is_said_in_the_singular_and_other_work_is_counted() =>
        Assert.Equal("Moving: 1 agent, 1 CI run, 2 others", Shown(Line(1), Line(2, "CI"), Line(3, "reviewer"), Line(4, "sam")).Groups[^1].Heading);

    [Fact]
    public void No_tab_counts_a_Moving_line_so_All_is_what_needs_you()
    {
        var home = Shown(HomePages.Row("a"), HomePages.Row("b", "question"), Line(1), Line(2, "CI"));

        Assert.Equal([2, 1, 0, 1, 0], home.Tabs.Select(static t => t.Count));
    }

    [Fact]
    public void Eight_lines_show_oldest_start_first_with_no_line_after_them()
    {
        var home = Shown([.. Lines(8).Reverse()]);

        Assert.Equal([.. Enumerable.Range(1, 8).Select(static n => "m" + n.ToString(CultureInfo.InvariantCulture))], home.Groups[^1].Rows.Select(static r => r.Key));
    }

    [Fact]
    public void Past_eight_lines_one_says_how_many_there_are_and_the_head_counts_them_all()
    {
        var home = Shown(Lines(11));

        Assert.Equal((9, "Title of m8", "Show all 11 in Agents"), (Titles(home).Length, Titles(home)[7], Titles(home)[8]));
        Assert.Equal(11, home.Groups[^1].Total);
    }

    [Fact]
    public void The_line_after_the_cap_is_the_same_row_across_reads_and_leaves_with_the_cap()
    {
        var home = Shown(Lines(9));
        var line = home.Groups[^1].Rows[^1];

        home.Show([HomePages.Of(Lines(10))], HomePages.Now);
        Assert.Same(line, home.Groups[^1].Rows[^1]);
        Assert.Equal("Show all 10 in Agents", line.Title);

        home.Show([HomePages.Of(Lines(8))], HomePages.Now);
        Assert.DoesNotContain(line, home.Groups[^1].Rows);
    }

    [Fact]
    public void The_row_with_the_focus_is_not_cut_by_the_cap()
    {
        var home = Shown(Lines(11));
        home.Held = home.Groups[^1].Rows[7];

        home.Show([HomePages.Of([.. Lines(11), Line(0)])], HomePages.Now);

        Assert.Equal(["Title of m7", "Title of m8", "Show all 12 in Agents"], Titles(home)[^3..]);
    }

    [Fact]
    public void No_line_offers_the_rest_when_every_line_shows()
    {
        var home = Shown(Lines(9));
        home.Held = home.Groups[^1].Rows[7];

        home.Show([HomePages.Of([.. Lines(8), Line(0)])], HomePages.Now);

        Assert.Equal(9, Titles(home).Length);
        Assert.Equal("Title of m8", Titles(home)[^1]);
    }
}
