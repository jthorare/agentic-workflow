using System.Globalization;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Linear;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Linear;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>Issue 3094: keyboard focus on a row follows its issue between the list and the since-you-looked card, and J, Tab and Enter work on the card's rows.</summary>
[Lane(TestLane.Integration)]
public sealed class LinearWorkOnceViewTests : FrameHost
{
    [Fact]
    public Task A_focused_row_keeps_the_focus_when_its_issue_moves_to_the_card_and_back() => OnUi(async () =>
    {
        var (window, shell) = await Page(RouteAnswer.Api("linear-since", "empty"));
        var title = Listed(window, "ENG-31") ?? throw new InvalidOperationException("ENG-31 is not listed");
        Assert.True(title.Focus(NavigationMethod.Tab));
        Settle(window);

        Server.LinearSinceAnswer = News("ENG-31");
        await shell.Linear.RetryStrip();
        await Until(window, () => Focused(window) is ("LinearSinceRowOpen", "ENG-31"), "the focus did not follow the issue into the card");

        await shell.Linear.MarkAllSeen();
        await Until(window, () => Focused(window) is ("LinearRowTitle", "ENG-31"), "the focus did not follow the issue back to the list");
    });

    [Fact]
    public Task J_and_Tab_reach_the_cards_rows_and_Enter_opens_the_focused_one() => OnUi(async () =>
    {
        var (window, shell) = await Page(News("ENG-57", "ENG-44"));
        var opened = new List<string>();
        shell.Linear.IssueRequested += (_, e) => opened.Add(e.Key);
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && t.Text == "Listed above, under Since you last looked");

        shell.Linear.Move(1);
        await Until(window, () => Focused(window) is ("LinearSinceRowOpen", "ENG-57"), "J did not focus the card's row");

        var second = window.GetVisualDescendants().OfType<Button>().Single(static b => b.Name == "LinearSinceRowOpen" && b.DataContext is LinearSinceRowViewModel row && string.Equals(row.Key, "ENG-44", StringComparison.Ordinal));
        Assert.True(second.Focus(NavigationMethod.Tab));
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Settle(window);

        Assert.Equal(("ENG-44", "ENG-44"), (shell.Linear.SelectedKey, Assert.Single(opened)));
    });

    [Fact]
    public Task The_page_does_not_scroll_when_a_read_moves_the_focused_row() => OnUi(async () =>
    {
        // why: the window is never shorter than 600 (ShellWindow.MinHeight), so the list has to be long for the page to scroll
        var (window, shell) = await Page(RouteAnswer.Api("linear-since", "empty"), height: 600, mine: Longer(12));
        var title = Listed(window, "ENG-31") ?? throw new InvalidOperationException("ENG-31 is not listed");
        Assert.True(title.Focus(NavigationMethod.Pointer));
        Settle(window);
        var page = window.GetVisualDescendants().OfType<ScrollViewer>().Single(static s => s.Name == "LinearScroll");
        page.Offset = new Vector(0, page.Extent.Height);
        Settle(window);
        var before = page.Offset.Y;
        Assert.True(before > 0, "the page does not scroll");

        Server.LinearSinceAnswer = News("ENG-31");
        await shell.Linear.RetryStrip();
        await Until(window, () => Focused(window) is ("LinearSinceRowOpen", "ENG-31"), "the focus did not follow the issue into the card");
        Settle(window);

        Assert.Equal(before, page.Offset.Y);
    });

    [Fact]
    public Task A_row_that_moves_while_focus_is_outside_the_view_gets_it_when_focus_falls_to_the_page() => OnUi(async () =>
    {
        var (window, shell) = await Page(RouteAnswer.Api("linear-since", "empty"));
        var title = Listed(window, "ENG-31") ?? throw new InvalidOperationException("ENG-31 is not listed");
        Assert.True(title.Focus(NavigationMethod.Tab));
        Settle(window);
        var outside = window.GetVisualDescendants().OfType<Button>()
            .First(static b => b.IsEffectivelyVisible && b.IsEffectivelyEnabled && b.Focusable && b.FindAncestorOfType<LinearWorkView>() is null);
        Assert.True(outside.Focus(NavigationMethod.Tab));

        Server.LinearSinceAnswer = News("ENG-31");
        await shell.Linear.RetryStrip();
        await Until(window, () => CardRow(window, "ENG-31"), "the card does not show ENG-31");
        Settle(window);
        Assert.Same(outside, window.FocusManager?.GetFocusedElement());

        var region = window.GetVisualDescendants().OfType<Border>().Single(static b => b.Name == "Page");
        Assert.True(region.Focus(NavigationMethod.Tab));

        await Until(window, () => Focused(window) is ("LinearSinceRowOpen", "ENG-31"), "the focus did not go to the issue's row");
    });

    [Fact]
    public Task Someone_who_moved_to_a_filter_keeps_the_focus_when_the_row_moves() => OnUi(async () =>
    {
        var (window, shell) = await Page(RouteAnswer.Api("linear-since", "empty"));
        var title = Listed(window, "ENG-31") ?? throw new InvalidOperationException("ENG-31 is not listed");
        Assert.True(title.Focus(NavigationMethod.Tab));
        Settle(window);
        var filter = window.GetVisualDescendants().OfType<ComboBox>().First(static c => c.IsEffectivelyVisible);
        Assert.True(filter.Focus(NavigationMethod.Tab));

        Server.LinearSinceAnswer = News("ENG-31");
        await shell.Linear.RetryStrip();
        await Until(window, () => CardRow(window, "ENG-31"), "the card does not show ENG-31");
        Settle(window);

        Assert.Same(filter, window.FocusManager?.GetFocusedElement());
    });

    private static bool CardRow(Window window, string key) =>
        window.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "LinearSinceRowOpen" && b.DataContext is LinearSinceRowViewModel row && row.Key == key);

    private static RouteAnswer News(params string[] keys)
    {
        var items = new JsonArray([.. keys.Select(static (key, i) => new JsonObject
        {
            ["kind"] = "mentioned",
            ["key"] = key,
            ["title"] = "News on " + key,
            ["actor"] = null,
            ["at"] = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"2025-12-31T23:{59 - i:00}:00Z"),
            ["from"] = null,
            ["to"] = null,
        })]);
        return LinearFixture.Served(new JsonObject { ["marker"] = "lin_08de48c5e9b68800", ["count"] = keys.Length, ["items"] = items });
    }

    // The served list of assigned issues with this many more rows, copies of its last one under their own keys.
    private static RouteAnswer Longer(int more)
    {
        var answer = LinearFixture.Golden("mine");
        var rows = answer["rows"]!.AsArray(); // why: a served list carries its rows
        var last = rows[^1]!; // why: the golden lists rows
        for (var n = 1; n <= more; n++)
        {
            var row = last.DeepClone();
            row["key"] = string.Create(CultureInfo.InvariantCulture, $"ENG-{100 + n}");
            row["record"] = $"linear:issue/00000000-0000-4000-8000-{n:x12}";
            rows.Add(row);
        }

        answer["total"] = rows.Count;
        return LinearFixture.Served(answer);
    }

    private static Button? Listed(Window window, string key) =>
        window.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.Name == "LinearRowTitle" && b.DataContext is LinearIssueRowViewModel row && row.Key == key);

    // the focused control's name and its issue
    private static (string?, string?) Focused(Window window) => window.FocusManager?.GetFocusedElement() is Control control
        ? (control.Name, (control.DataContext as LinearSinceRowViewModel)?.Key ?? (control.DataContext as LinearIssueRowViewModel)?.Key)
        : (null, null);

    private async Task<(Window Window, ShellViewModel Shell)> Page(RouteAnswer since, double height = 900, RouteAnswer? mine = null)
    {
        var assigned = mine ?? RouteAnswer.Api("linear-issues", "mine");
        Server.LinearIssuesFor = query => query.Group == "teams" ? RouteAnswer.Api("linear-issues", "teams-page2") : assigned;
        Server.LinearSinceAnswer = since;
        var (window, shell) = await Connected(width: 1400, height: height);
        shell.GoTo(PageId.Work);
        shell.Linear.Choose(linear: true);
        await Until(window, () => Listed(window, "ENG-31") is not null);
        Settle(window);
        return (window, shell);
    }
}
