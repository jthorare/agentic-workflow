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
        home.Groups[1].IsCollapsed = true;

        Read(home, HomePages.Row("a"));
        Assert.Equal("Needs you", Assert.Single(home.Groups).Heading);
        Read(home, HomePages.Row("a"), Moving("n"));

        Assert.Equal((2, true, "n"), (home.Groups.Count, home.Groups[1].IsCollapsed, Assert.Single(home.Groups[1].Rows).Key));
    }
}
