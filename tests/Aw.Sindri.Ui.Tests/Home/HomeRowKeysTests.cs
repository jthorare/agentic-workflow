using System.Text;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Home;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Home;

namespace Aw.Sindri.Ui.Tests.Home;

/// <summary>Home as rows, the row keys and the read states (#3733, #4226): peek, open, actions, back, loading, failed read, stale banner and the Snoozed toggle.</summary>
[Lane(TestLane.Unit)]
public sealed class HomeRowKeysTests
{
    private static readonly DateTimeOffset _now = new(2026, 11, 12, 9, 10, 0, TimeSpan.Zero);

    private static HomeView Page(string scenario) => AwJson.Deserialize<HomeView>(Encoding.UTF8.GetBytes(GoldenFiles.Api("home", scenario)), SindriApiClient.Json).Value;

    private static HomeRowsViewModel Shown(HomeView page)
    {
        var home = new HomeRowsViewModel();
        home.Show(page, _now);
        return home;
    }

    [Fact]
    public void Peek_opens_the_pane_on_the_row_and_a_second_peek_of_the_same_row_closes_it()
    {
        var home = Shown(Page("fixture"));
        var row = home.Groups[0].Rows[1];

        home.Peek(row);
        Assert.True(home.IsPeeking);
        Assert.Equal(row.Title, home.PeekTitle);
        Assert.Equal(row.Key, home.Peeked?.Key);
        Assert.NotEmpty(home.PeekFields);

        home.Peek(row);
        Assert.False(home.IsPeeking);
    }

    [Fact]
    public void Back_closes_an_open_peek_and_does_nothing_when_none_is_open()
    {
        var home = Shown(Page("fixture"));
        home.Peek(home.Groups[0].Rows[0]);

        home.Back();
        home.Back();

        Assert.False(home.IsPeeking);
    }

    [Fact]
    public void Open_raises_OpenRequested_with_the_row_and_Actions_raises_ActionsRequested()
    {
        var home = Shown(Page("fixture"));
        var row = home.Groups[0].Rows[2];
        var seen = new List<string>();
        home.OpenRequested += (_, e) => seen.Add("open " + e.Row.Key);
        home.ActionsRequested += (_, e) => seen.Add("actions " + e.Row.Key);

        home.Open(row);
        home.Actions(row);
        home.Open(row: null);   // a list with no cursor row asks for nothing

        Assert.Equal(["open " + row.Key, "actions " + row.Key], seen, StringComparer.Ordinal);
    }

    [Fact]
    public void Home_is_loading_until_the_first_read_answers()
    {
        var home = new HomeRowsViewModel();
        Assert.True(home.IsLoading);

        home.Show(Page("fixture"), _now);

        Assert.False(home.IsLoading);
    }

    [Fact]
    public void A_failed_read_shows_the_failed_line_keeps_the_rows_and_never_says_nothing_is_waiting()
    {
        var home = Shown(Page("fixture"));

        home.MarkFailed();

        Assert.Equal((false, "Couldn't read Home"), (home.IsLoading, home.FailedLine));
        Assert.Equal(6, home.Groups[0].Rows.Count);
        Assert.Null(home.EmptyLine);
    }

    [Fact]
    public void A_failed_first_read_ends_loading_and_leaves_no_empty_line()
    {
        var home = new HomeRowsViewModel();

        home.MarkFailed();

        Assert.Equal((false, "Couldn't read Home"), (home.IsLoading, home.FailedLine));
        Assert.Null(home.EmptyLine);
    }

    [Fact]
    public void Retry_raises_RetryRequested_and_the_next_good_read_clears_the_failed_line()
    {
        var home = new HomeRowsViewModel();
        var retries = 0;
        home.RetryRequested += (_, _) => retries++;
        home.MarkFailed();

        home.Retry();
        home.Show(Page("fixture"), _now);

        Assert.Equal(1, retries);
        Assert.Null(home.FailedLine);
    }

    [Fact]
    public void A_degraded_page_shows_the_stale_banner_and_a_whole_page_clears_it()
    {
        var degraded = Page("fixture") with { Degraded = [new HomeDegradedView("source-stale", "GitHub last read 12 min ago")] };
        var home = Shown(degraded);
        Assert.Equal("GitHub last read 12 min ago", home.StaleText);

        home.Show(Page("fixture"), _now);

        Assert.Null(home.StaleText);
    }

    [Fact]
    public void The_Snoozed_toggle_adds_snoozed_rows_to_the_list_and_leaves_the_open_counts()
    {
        var home = Shown(Page("snoozed"));
        Assert.Equal((0, "Snoozed (1)", false), (home.Groups.Sum(g => g.Rows.Count), home.SnoozedText, home.ShowSnoozed));

        home.SetSnoozed(on: true);

        Assert.Equal((1, true, 0), (home.Groups.Sum(g => g.Rows.Count), home.ShowSnoozed, home.Tabs[0].Count));
        Assert.Null(home.EmptyLine);

        home.SetSnoozed(on: false);
        Assert.Equal(0, home.Groups.Sum(g => g.Rows.Count));
    }
}
