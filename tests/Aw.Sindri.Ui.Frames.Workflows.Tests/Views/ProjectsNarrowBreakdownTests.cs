using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Projects;
using Aw.Sindri.Ui.Views.Projects;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>At 1000 px, the State group cannot stand in for the health dot (#4186). Exercise the narrow toolbar (#4153) and both paths to the PR breakdown (#5226).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class ProjectsNarrowBreakdownTests : FrameHost
{
    private const string LongName = "Search relevance and ranking experiments across multiple regions with personalized recommendations";
    private const string Reason = "Off track: 1 of 1 PR blocked: 1 with conflicts";

    private const string LegacyRisk = "At risk: 1 of 5 PRs red, 1 with conflicts, 1 changes requested";
    private const string Dependency = "Depends on Mobile app";
    private const string Prerequisite = "Prerequisite project: Mobile app";

    // Projects represent prerequisites using the owner's notes and links. Both projects depend on the same third one.
    private static void AddDependency(JsonNode card, JsonNode prerequisite)
    {
        card["notes"] = Dependency;
        card["links"]!.AsArray().Add(new JsonObject // why: both dependent projects have links arrays in the mixed golden
        {
            ["label"] = Prerequisite,
            ["url"] = prerequisite["links"]![0]!["url"]!.DeepClone(), // why: Mobile app has a URL on its first link
        });
    }

    private static string Served()
    {
        var list = JsonNode.Parse(GoldenFiles.Api("projects", "mixed"))!; // why: the golden is a JSON document
        var card = list["projects"]![0]!; // why: the mixed golden starts with Checkout rewrite
        card["name"] = LongName;
        var projects = list["projects"]!.AsArray(); // why: the mixed golden contains a projects array
        AddDependency(card, projects[2]!); // why: Mobile app is the third project
        AddDependency(projects[1]!, projects[2]!); // why: Kitchen and Mobile app occupy the next two slots after Checkout rewrite
        var truth = card["truth"]!; // why: Checkout rewrite includes its truth object
        truth["health"] = new JsonObject { ["level"] = "offTrack", ["blocked"] = 1, ["reason"] = Reason };
        truth["openPrs"] = new JsonArray(new JsonObject
        {
            ["url"] = "https://github.com/acme/search/pull/17",
            ["repo"] = "acme/search",
            ["number"] = 17,
            ["title"] = "Adjust weights",
            ["state"] = "waiting",
            ["decidedAt"] = null,
            ["waitingOn"] = "Mira",
        });
        return list.ToJsonString();
    }

    [Theory]
    [InlineData(1000, true)]
    [InlineData(1000, false)]
    [InlineData(1728, true)]
    [InlineData(1728, false)]
    public Task State_grouping_keeps_the_dot_and_overdue_date_and_opens_the_full_reason_without_opening_the_sheet(int width, bool keyboard) => OnUi(async () =>
    {
        Server.ProjectsAnswer = new RouteAnswer(HttpStatusCode.OK, Served());
        var (window, shell) = await Connected(width: width, height: 700);
        shell.Projects.SetView(ProjectView.All);
        shell.Projects.SetGrouping(ProjectGrouping.State);
        shell.GoTo(PageId.Projects);
        await Until(window, () => !shell.Projects.IsLoading && shell.Projects.HasRows, "Projects never drew its rows");
        Settle(window);
        CheckBar(window, shell.Projects, width);
        var row = window.GetVisualDescendants().OfType<ProjectRow>().First(r => r.IsEffectivelyVisible && Named<TextBlock>(r, "ProjectRowNameText").Text == LongName);
        var name = Named<TextBlock>(row, "ProjectRowNameText");
        if (width == 1000)
        {
            Assert.Contains(name.TextLayout.TextLines, line => line.HasCollapsed);
        }
        CheckColumns(window, row);
        var dot = row.GetVisualDescendants().OfType<Ellipse>().First(d => d.Classes.Contains("health"));
        Assert.True(dot.IsEffectivelyVisible && dot.Bounds.Width > 0);
        Assert.True(name.TranslatePoint(new Point(name.Bounds.Width, 0), row)?.X <= dot.TranslatePoint(default, row)?.X);
        Frame(window, (keyboard ? "projects-state-rest-" : "projects-state-mouse-") + width.ToString(CultureInfo.InvariantCulture), prefix: string.Empty);

        var button = Named<Button>(row, "ProjectRowDetails");
        var flyout = Assert.IsType<Flyout>(button.Flyout);
        Activate(window, button, keyboard);
        await Until(window, () => flyout.IsOpen, "the blocked count did not open a flyout");
        Settle(window);
        var reason = Assert.IsType<TextBlock>(flyout.Content);
        Assert.Equal(Reason, reason.Text);
        Assert.Equal(TextWrapping.Wrap, reason.TextWrapping);
        CheckColumns(window, row);
        Assert.True(reason.IsEffectivelyVisible);
        Assert.DoesNotContain(reason.TextLayout.TextLines, line => line.HasCollapsed);
        Assert.False(shell.IsSheetShown);
        flyout.Hide();
    });

    private static double Left(Control cell, Window window) => cell.TranslatePoint(default, window)?.X ?? double.NaN;

    private static void CheckColumns(Window window, ProjectRow row, string expected = "1 blocked")
    {
        var reviewer = Named<TextBlock>(row, "ProjectRowReviewer");
        var target = Named<TextBlock>(row, "ProjectRowTarget");
        var age = Named<TextBlock>(row, "ProjectRowAge");
        var button = Named<Button>(row, "ProjectRowDetails");
        var count = Named<TextBlock>(row, "ProjectRowBlocked");
        Assert.Equal(expected, count.Text);
        Assert.Equal("Mira", reviewer.Text);
        Assert.Equal("Jan 31 passed", target.Text);
        foreach (var cell in new[] { reviewer, target, count })
        {
            Assert.True(cell.IsEffectivelyVisible && cell.Bounds.Width > 0);
            Assert.DoesNotContain(cell.TextLayout.TextLines, line => line.HasCollapsed);
        }

        var headers = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).ToList();
        Assert.Equal(Left(headers.First(t => t.Text == "Waiting on"), window), Left(reviewer, window));
        Assert.Equal(Left(headers.First(t => t.Text == "Target"), window), Left(target, window));
        Assert.Equal(Left(headers.First(t => t.Text == "PRs"), window), Left(Named<Border>(row, "ProjectRowPrs"), window));
        Assert.True(Left(button, window) + button.Bounds.Width <= Left(reviewer, window));
        Assert.True(Left(reviewer, window) + reviewer.Bounds.Width <= Left(target, window));
        Assert.True(Left(target, window) + target.Bounds.Width <= Left(age, window));
        Assert.True(Left(age, window) + age.Bounds.Width <= window.Bounds.Width);
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(1728)]
    public Task A_project_dependency_with_zero_PRs_shows_on_the_sheet_without_a_PR_blocker_or_reviewer(int width) => OnUi(async () =>
    {
        var list = Served();
        Server.ProjectsAnswer = new RouteAnswer(HttpStatusCode.OK, list);
        var project = JsonNode.Parse(list)!["projects"]![1]!; // why: the fixture above is a JSON list
        var id = project["id"]!.GetValue<string>(); // why: Served preserves Kitchen's ID from the mixed golden
        var sheet = JsonNode.Parse(GoldenFiles.Api("projects-id", "attached"))!; // why: the golden is a JSON document
        sheet["project"] = project.DeepClone();
        Server.ProjectAnswers[id] = new RouteAnswer(HttpStatusCode.OK, sheet.ToJsonString());
        var (window, shell) = await Connected(width: width, height: 900);
        shell.Projects.SetView(ProjectView.All);
        shell.GoTo(PageId.Projects);
        await Until(window, () => !shell.Projects.IsLoading && shell.Projects.HasRows, "Projects never drew its rows");
        Settle(window);
        var rows = window.GetVisualDescendants().OfType<ProjectRow>().Where(r => r.IsEffectivelyVisible).ToList();
        var dependent = rows.First(r => Named<TextBlock>(r, "ProjectRowNameText").Text == "Kitchen");
        Assert.False(Visible(dependent, "ProjectRowDetails"));
        Assert.False(Visible(dependent, "ProjectRowBlocked"));
        Assert.Equal(string.Empty, Named<TextBlock>(dependent, "ProjectRowReviewer").Text);
        var blocked = rows.First(r => Named<TextBlock>(r, "ProjectRowNameText").Text == LongName);
        CheckColumns(window, blocked);
        shell.Projects.RequestOpen(new DeepLink(DeepLinkKind.Project, Uri.EscapeDataString(id)));
        await Until(window, () => shell.ProjectSheet.IsShown, "the project sheet never showed");
        Settle(window);
        var words = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text);
        Assert.Contains(Dependency, words, StringComparer.Ordinal);
        Assert.Contains(Prerequisite, words, StringComparer.Ordinal);
        Frame(window, "projects-dependency-" + width.ToString(CultureInfo.InvariantCulture), prefix: string.Empty);
    });

    // Legacy reasons can give overlapping totals for red CI, conflicts and requested changes.
    // Keep the full sentence behind a disclosure and never sum those counts.
    private static string LegacyData()
    {
        var list = JsonNode.Parse(Served())!; // why: the synthetic list above is JSON
        var projects = list["projects"]!.AsArray(); // why: Served retains the projects array from the mixed golden
        var card = projects[0]!; // why: Served keeps Checkout rewrite first
        projects.Clear();
        for (var i = 0; i < 12; i++)
        {
            var copy = card.DeepClone();
            copy["id"] = string.Create(CultureInfo.InvariantCulture, $"linear:project/00000000-0000-4000-8000-{i + 201:D12}");
            copy["name"] = string.Create(CultureInfo.InvariantCulture, $"{LongName} {i}");
            var truth = copy["truth"]!; // why: each copy inherits the truth object populated by Served
            if (i < 2)
            {
                AddLegacyHealth(truth, i);
            }
            else
            {
                truth["health"] = null;
                truth["openPrs"] = new JsonArray();
            }

            projects.Add(copy);
        }

        return list.ToJsonString();
    }

    private static void AddLegacyHealth(JsonNode truth, int i)
    {
        var level = i == 0 ? "atRisk" : "offTrack";
        truth["health"] = new JsonObject { ["level"] = level, ["reason"] = i == 0 ? LegacyRisk : Reason };
        var pulls = truth["openPrs"]!.AsArray(); // why: Served assigns an openPrs array to the template
        for (var n = 2; i == 0 && n <= 5; n++)
        {
            var pull = pulls[0]!.DeepClone(); // why: Served seeds the array with PR 17
            pull["number"] = n;
            pull["url"] = string.Create(CultureInfo.InvariantCulture, $"https://github.com/acme/search/pull/{n}");
            pull["state"] = n == 2 ? "ciRed" : "ready";
            pull["waitingOn"] = null;
            pulls.Add(pull);
        }
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(1728)]
    public Task Older_servers_keep_the_total_and_disclosure_for_risky_rows_and_all_ten_empty_rows_stay_clear(int width) => OnUi(async () =>
    {
        Server.ProjectsAnswer = new RouteAnswer(HttpStatusCode.OK, LegacyData());
        var (window, shell) = await Connected(width: width, height: 1000);
        shell.Projects.SetView(ProjectView.MyWork);
        shell.GoTo(PageId.Projects);
        await Until(window, () => !shell.Projects.IsLoading && shell.Projects.HasRows, "Projects never drew its rows");
        Settle(window);
        var rows = window.GetVisualDescendants().OfType<ProjectRow>().Where(r => r.IsEffectivelyVisible).ToList();
        Assert.Equal(12, rows.Count);
        foreach (var row in rows)
        {
            var card = Assert.IsType<ProjectCardViewModel>(row.DataContext);
            if (!card.HasHealth)
            {
                Assert.False(Visible(row, "ProjectRowDetails"));
                Assert.False(Visible(row, "ProjectRowBlocked"));
                Assert.True(row.TranslatePoint(new Point(0, row.Bounds.Height), window)?.Y <= window.Bounds.Height);
                continue;
            }

            Assert.False(Visible(row, "ProjectRowReason"));
            Assert.Contains(Named<Border>(row, "ProjectRowPrs").GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && t.Text == (card.IsAtRisk ? "5" : "1"));
            CheckColumns(window, row, "Blockers");
            var button = Named<Button>(row, "ProjectRowDetails");
            var flyout = Assert.IsType<Flyout>(button.Flyout);
            Activate(window, button, keyboard: true);
            await Until(window, () => flyout.IsOpen, "missing legacy breakdown");
            Settle(window);
            Assert.Equal(card.IsAtRisk ? LegacyRisk : Reason, Assert.IsType<TextBlock>(flyout.Content).Text);
            CheckColumns(window, row, "Blockers");
            flyout.Hide();
            Settle(window);
        }

        Assert.Equal(10, rows.Count(r => !Visible(r, "ProjectRowDetails")));
    });

    private static void Activate(Window window, Button button, bool keyboard)
    {
        if (keyboard)
        {
            Assert.True(button.Focus(NavigationMethod.Tab));
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, keySymbol: null);
            return;
        }

        var point = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window) ?? throw new InvalidOperationException("button missing");
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
    }

    private static void CheckBar(Window window, ProjectsPageViewModel projects, int width)
    {
        var search = Named<TextBox>(window, "ProjectsSearch");
        Assert.False(search.IsFocused);
        Assert.True(search.Bounds.Width >= 160);
        Assert.True(Visible(window, "ProjectsKeys"));
        Assert.Equal("In progress", Named<TextBlock>(window, "ProjectsGroupHeading").Text);
        foreach (var (key, label) in new[] { ("ProjectsSort", projects.SortLabel), ("ProjectsGroup", projects.GroupLabel) })
        {
            var button = Named<Button>(window, key);
            Assert.Equal(width == 1728, button.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == label).IsEffectivelyVisible);
        }
    }
}
