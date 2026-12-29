using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Home;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Home;

namespace Aw.Sindri.Ui.Tests.Home;

/// <summary>A read of Home changes what differs and keeps the rest: the same tabs, groups and rows, and each group's fold (issue 7234).</summary>
[Lane(TestLane.Unit)]
public sealed class HomeRowsInPlaceTests
{
    private static HomeRowView Moving(string id) => HomePages.Row(id) with { Group = "moving", WaitsOn = "CI" };

    private static HomeRowsViewModel Shown(params HomeRowView[] rows)
    {
        var home = new HomeRowsViewModel();
        Read(home, rows);
        return home;
    }

    private static void Read(HomeRowsViewModel home, params HomeRowView[] rows) => home.Show([HomePages.Of(rows)], HomePages.Now);

    [Fact]
    public void The_same_read_keeps_every_tab_group_and_row_and_no_row_says_it_changed()
    {
        var home = Shown(HomePages.Row("a"), Moving("m"));
        var (tabs, groups, rows) = (home.Tabs.ToList(), home.Groups.ToList(), home.Groups.SelectMany(static g => g.Rows).ToList());
        var changes = 0;
        rows.ForEach(r => r.PropertyChanged += (_, _) => changes++);
        tabs.ForEach(t => t.PropertyChanged += (_, _) => changes++);

        Read(home, HomePages.Row("a"), Moving("m"));

        Assert.Equal(tabs, home.Tabs, ReferenceEqualityComparer.Instance);
        Assert.Equal(groups, home.Groups, ReferenceEqualityComparer.Instance);
        Assert.Equal(rows, home.Groups.SelectMany(static g => g.Rows), ReferenceEqualityComparer.Instance);
        Assert.Equal(0, changes);
    }

    [Fact]
    public void A_row_with_new_words_is_the_same_row_and_says_so_once()
    {
        var home = Shown(HomePages.Row("a"), HomePages.Row("b"));
        var (first, second) = (home.Groups[0].Rows[0], home.Groups[0].Rows[1]);
        var (changed, unchanged) = (0, 0);
        first.PropertyChanged += (_, _) => changed++;
        second.PropertyChanged += (_, _) => unchanged++;

        Read(home, HomePages.Row("a") with { Title = "New title" }, HomePages.Row("b"));

        Assert.Same(first, home.Groups[0].Rows[0]);
        Assert.Equal(("New title", 1, 0), (first.Title, changed, unchanged));
    }

    [Fact]
    public void A_folded_group_stays_folded_when_it_leaves_and_comes_back()
    {
        var home = Shown(HomePages.Row("a"), Moving("m"));
        home.MovingExpanded = true;
        home.Groups[1].IsCollapsed = true;

        Read(home, HomePages.Row("a"));
        Assert.Equal("Needs you", Assert.Single(home.Groups).Heading);
        Read(home, HomePages.Row("a"), Moving("n"));

        Assert.Equal((2, true, "n"), (home.Groups.Count, home.Groups[1].IsCollapsed, Assert.Single(home.Groups[1].Rows).Key));
    }

    private static HomeRowsViewModel Folded(params HomeRowView[] rows)
    {
        var home = Shown(rows);
        foreach (var group in home.Groups)
        {
            group.IsCollapsed = true;
        }

        return home;
    }

    [Fact]
    public void A_swapped_question_with_the_same_count_unfolds_Needs_you()
    {
        var home = Folded(HomePages.Row("a"), Moving("m"));

        Read(home, HomePages.Row("b"), Moving("m"));

        Assert.Equal((false, true), (home.Groups[0].IsCollapsed, home.Groups[1].IsCollapsed));
    }

    [Fact]
    public void An_unchanged_read_keeps_Needs_you_folded()
    {
        var home = Folded(HomePages.Row("a"), Moving("m"));

        Read(home, HomePages.Row("a"), Moving("m"));

        Assert.True(home.Groups[0].IsCollapsed);
    }

    [Fact]
    public void A_row_that_comes_from_Moving_unfolds_Needs_you()
    {
        var home = Folded(HomePages.Row("a"), Moving("m"));

        Read(home, HomePages.Row("a"), HomePages.Row("m"));

        Assert.False(home.Groups[0].IsCollapsed);
    }

    [Fact]
    public void A_filter_pick_unfolds_nothing()
    {
        var home = Folded(HomePages.Row("a", repo: "api"), HomePages.Row("b", repo: "web"));

        home.Filters[0].Pick("web");
        Read(home, HomePages.Row("a", repo: "api"), HomePages.Row("b", repo: "web"));

        Assert.True(home.Groups[0].IsCollapsed);
    }

    [Fact]
    public void A_tab_change_unfolds_Needs_you_and_keeps_Moving_folded()
    {
        var home = Folded(HomePages.Row("a"), Moving("m"));

        home.Select(HomeSplit.Reviews);

        Assert.Equal((false, true), (home.Groups[0].IsCollapsed, home.Groups[1].IsCollapsed));
    }

    [Fact]
    public void A_tab_whose_only_rows_are_moving_unfolds_Moving()
    {
        var home = Folded(Moving("m"));

        home.Select(HomeSplit.Reviews);

        Assert.False(Assert.Single(home.Groups).IsCollapsed);
    }

    [Fact]
    public void A_new_minion_row_unfolds_the_Minion_group()
    {
        var home = new HomeRowsViewModel();
        ReadMinion(home, "y");
        home.Select(HomeSplit.Minion);
        home.Groups[0].IsCollapsed = true;

        ReadMinion(home, "z");

        Assert.False(home.Groups[0].IsCollapsed);
    }

    [Fact]
    public void Home_opens_with_Needs_you_unfolded_and_Moving_as_it_was_left()
    {
        var home = Folded(HomePages.Row("a"), Moving("m"));

        home.Open();

        Assert.Equal((false, true), (home.Groups[0].IsCollapsed, home.Groups[1].IsCollapsed));
    }

    [Fact]
    public void Moving_starts_folded()
    {
        var home = Shown(HomePages.Row("a"), Moving("m"));

        Assert.Equal((false, true, false), (home.Groups[0].IsCollapsed, home.Groups[1].IsCollapsed, home.MovingExpanded));
    }

    [Fact]
    public void A_tab_change_puts_Moving_back_as_the_person_left_it()
    {
        var home = Shown(HomePages.Row("a", "question"), Moving("m"));

        home.Select(HomeSplit.Reviews);
        Assert.False(Assert.Single(home.Groups).IsCollapsed);
        home.Select(HomeSplit.All);

        Assert.Equal((true, false), (home.Groups[1].IsCollapsed, home.MovingExpanded));
    }

    private static void ReadMinion(HomeRowsViewModel home, string id) =>
        home.Show([HomePages.Of()], HomePages.Now, minion: [HomePages.Of(HomePages.Row(id) with { Channel = "minion" })]);
}
