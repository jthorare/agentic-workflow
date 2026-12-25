using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.NeedsYou;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Frames.Tests.Views;

/// <summary>Focusable row lists keep Down inside the list and jump to the ends on Home and End; Projects also pages a screen on PageUp and PageDown (#2951).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class RowKeysAdoptedTests : FrameHost
{
    private static void Press(Window window, Key key, PhysicalKey physical)
    {
        window.KeyPress(key, RawInputModifiers.None, physical, keySymbol: null);
        Settle(window);
    }

    private static IInputElement? Focused(Window window) => window.FocusManager?.GetFocusedElement();

    private static void AssertWalks(Window window, IReadOnlyList<Control> rows)
    {
        Assert.True(rows.Count >= 3, "expected at least three rows");
        Assert.True(rows[0].Focus(NavigationMethod.Tab));
        Settle(window);

        Press(window, Key.Down, PhysicalKey.ArrowDown);
        Assert.Same(rows[1], Focused(window));

        Press(window, Key.End, PhysicalKey.End);
        Assert.Same(rows[^1], Focused(window));

        Press(window, Key.Down, PhysicalKey.ArrowDown);
        Assert.Same(rows[^1], Focused(window));

        Press(window, Key.Home, PhysicalKey.Home);
        Assert.Same(rows[0], Focused(window));

        Press(window, Key.Up, PhysicalKey.ArrowUp);
        Assert.Same(rows[0], Focused(window));
    }

    private static string LinearIssuesJson(int count)
    {
        var doc = JsonNode.Parse(GoldenFiles.Api("linear-issues", "mine"))!.AsObject();   // why: the golden is a JSON object
        var template = doc["rows"]!.AsArray()[0]!;   // why: the golden holds at least one issue row
        var rows = new JsonArray();
        for (var i = 1; i <= count; i++)
        {
            var row = template.DeepClone();
            var n = i.ToString(CultureInfo.InvariantCulture);
            row["key"] = "ENG-" + n;
            row["record"] = string.Create(CultureInfo.InvariantCulture, $"linear:issue/00000000-0000-4000-8000-{i:D12}");
            row["title"] = "Issue " + n;
            rows.Add(row);
        }

        doc["rows"] = rows;
        doc["total"] = count;
        return doc.ToJsonString();
    }

    private static string LinearSinceJson(int count)
    {
        var items = new JsonArray();
        for (var i = 1; i <= count; i++)
        {
            var n = i.ToString(CultureInfo.InvariantCulture);
            items.Add(new JsonObject { ["kind"] = "assigned", ["key"] = "ENG-" + n, ["title"] = "Update " + n, ["actor"] = null, ["at"] = "2025-12-31T23:00:00Z", ["from"] = null, ["to"] = null });
        }

        return new JsonObject { ["marker"] = "lin_08de48c5e9b68800", ["count"] = count, ["items"] = items }.ToJsonString();
    }

    private static string WorkflowsJson(int count)
    {
        var list = new JsonArray();
        for (var i = 1; i <= count; i++)
        {
            var n = i.ToString(CultureInfo.InvariantCulture);
            list.Add(new JsonObject
            {
                ["slug"] = "wf-" + n,
                ["name"] = "Workflow " + n,
                ["activeRevision"] = 1,
                ["latestRevision"] = 1,
                ["changedBy"] = "owner",
                ["changedAt"] = "2026-01-01T00:00:00Z",
                ["trigger"] = "By hand",
                ["paused"] = false,
                ["nextRunAt"] = null,
                ["lastRun"] = null,
                ["recent"] = new JsonArray(),
            });
        }

        return new JsonObject { ["workflows"] = list }.ToJsonString();
    }

    private static string RunWithThreeStepsJson()
    {
        var run = JsonNode.Parse(GoldenFiles.Api("workflow-runs-run", "finished"))!.AsObject();   // why: the golden is a JSON object
        var nodes = run["nodes"]!.AsArray();   // why: the golden holds a nodes array
        var agent = nodes.Single(n => string.Equals((string?)n!["node"], "agent", StringComparison.Ordinal))!;   // why: the golden has an agent node
        for (var i = 1; i <= 2; i++)
        {
            var extra = agent.DeepClone();
            extra["itemIndex"] = i;
            nodes.Add(extra);
        }

        return run.ToJsonString();
    }

    private static string ProjectsJson(int count)
    {
        var doc = JsonNode.Parse(GoldenFiles.Api("projects", "mixed"))!.AsObject();   // why: the golden is a JSON object
        var template = doc["projects"]!.AsArray()[0]!;   // why: the golden holds at least one project
        var projects = new JsonArray();
        var start = DateTimeOffset.Parse("2025-12-31T23:59:00Z", CultureInfo.InvariantCulture);
        for (var i = 1; i <= count; i++)
        {
            var item = template.DeepClone();
            item["id"] = string.Create(CultureInfo.InvariantCulture, $"linear:project/00000000-0000-4000-8000-{i:D12}");
            item["name"] = string.Create(CultureInfo.InvariantCulture, $"Project {i:D2}");
            item["state"] = "inProgress";
            item["finishedAt"] = null;
            item["lastActivity"] = start.AddMinutes(-i).ToString("O", CultureInfo.InvariantCulture);
            projects.Add(item);
        }

        doc["projects"] = projects;
        return doc.ToJsonString();
    }

    [Fact]
    public Task Home_NeedsYou_rows_stay_in_the_list_on_Down_and_reach_the_last_row_on_End() => OnUi(async () =>
    {
        Server.NeedsYouView = RouteAnswer.Api("needs-you", "empty");
        var (window, shell) = await Connected(width: 1280, height: 900);
        shell.ShowNeedsYou(new NeedsYouFeed([NeedsYouRows.Park("park:ITM-1"), NeedsYouRows.Park("park:ITM-2"), NeedsYouRows.Park("park:ITM-3"), NeedsYouRows.Park("park:ITM-4")], string.Empty));
        Settle(window);

        List<Border> rows = [.. Named<ItemsControl>(window, "NeedsYouRows").GetVisualDescendants().OfType<Border>().Where(b => string.Equals(b.Name, "RowFrame", StringComparison.Ordinal) && b.IsEffectivelyVisible)];
        AssertWalks(window, rows);
    });

    [Fact]
    public Task Linear_issue_rows_stay_in_the_list_on_Down_and_reach_the_last_row_on_End() => OnUi(async () =>
    {
        Server.LinearIssuesAnswer = new RouteAnswer(HttpStatusCode.OK, LinearIssuesJson(4));
        Server.LinearSinceAnswer = new RouteAnswer(HttpStatusCode.OK, LinearSinceJson(4));
        var (window, shell) = await Connected(width: 1280, height: 900);
        shell.GoTo(PageId.Work);
        shell.Linear.Choose(linear: true);
        await Until(window, () => !shell.Linear.IsLoading && Visible(window, "LinearGroups"), "the Linear issues never showed");

        var firstGroup = Named<ItemsControl>(window, "LinearGroups").GetVisualDescendants().OfType<ItemsControl>().First();
        List<Border> rows = [.. firstGroup.GetVisualDescendants().OfType<Border>().Where(b => string.Equals(b.Name, "LinearRowFrame", StringComparison.Ordinal) && b.IsEffectivelyVisible)];
        AssertWalks(window, rows);
    });

    [Fact]
    public Task Linear_since_updates_rows_stay_in_the_list_on_Down_and_reach_the_last_row_on_End() => OnUi(async () =>
    {
        Server.LinearSinceAnswer = new RouteAnswer(HttpStatusCode.OK, LinearSinceJson(4));
        var (window, shell) = await Connected(width: 1280, height: 900);
        shell.GoTo(PageId.Work);
        shell.Linear.Choose(linear: true);
        await Until(window, () => !shell.Linear.IsLoading && Visible(window, "LinearStripGroups"), "the Linear updates never showed");

        List<Button> rows = [.. Named<ItemsControl>(window, "LinearStripGroups").GetVisualDescendants().OfType<Button>().Where(b => string.Equals(b.Name, "LinearSinceRowOpen", StringComparison.Ordinal) && b.IsEffectivelyVisible)];
        AssertWalks(window, rows);
    });

    [Fact]
    public Task Workflows_list_rows_stay_in_the_list_on_Down_and_reach_the_last_row_on_End() => OnUi(async () =>
    {
        Server.WorkflowsAnswer = new RouteAnswer(HttpStatusCode.OK, WorkflowsJson(4));
        var (window, shell) = await Connected(width: 1280, height: 900);
        shell.GoTo(PageId.Workflows);
        await Until(window, () => shell.Workflows.Rows.Count == 4 && Visible(window, "WorkflowRows"), "the Workflows list never showed");

        List<Border> rows = [.. Named<ItemsControl>(window, "WorkflowRows").GetVisualDescendants().OfType<Border>().Where(b => string.Equals(b.Name, "WorkflowRow", StringComparison.Ordinal) && b.IsEffectivelyVisible)];
        AssertWalks(window, rows);
    });

    [Fact]
    public Task Workflow_runs_rows_stay_in_the_list_on_Down_and_reach_the_last_row_on_End() => OnUi(async () =>
    {
        Server.WorkflowAnswers["morning-check"] = RouteAnswer.Api("workflows-slug", "found");
        Server.WorkflowRunsAnswers["morning-check"] = RouteAnswer.Api("workflows-slug-runs", "list-three");
        var (window, shell) = await Connected(width: 1280, height: 900);
        shell.GoTo(PageId.Workflows);
        await Until(window, () => shell.Workflows.Rows.Count > 0, "the Workflows list never loaded");
        await shell.Workflows.OpenWorkflow("morning-check", CancellationToken.None);
        await Until(window, () => shell.Workflows.Runs.Rows.Count == 3 && Visible(window, "RunRows"), "the workflow runs never showed");

        List<Border> rows = [.. Named<ItemsControl>(window, "RunRows").GetVisualDescendants().OfType<Border>().Where(b => string.Equals(b.Name, "RunRow", StringComparison.Ordinal) && b.IsEffectivelyVisible)];
        AssertWalks(window, rows);
    });

    [Fact]
    public Task Workflow_run_step_rows_stay_in_the_list_on_Down_and_reach_the_last_row_on_End() => OnUi(async () =>
    {
        Server.WorkflowAnswers["morning-check"] = RouteAnswer.Api("workflows-slug", "found");
        Server.WorkflowRunsAnswers["morning-check"] = RouteAnswer.Api("workflows-slug-runs", "list-three");
        Server.WorkflowRunAnswers["morning-check@1:1"] = new RouteAnswer(HttpStatusCode.OK, RunWithThreeStepsJson());
        var (window, shell) = await Connected(width: 1280, height: 900);
        shell.GoTo(PageId.Workflows);
        await Until(window, () => shell.Workflows.Rows.Count > 0, "the Workflows list never loaded");
        await shell.Workflows.OpenWorkflow("morning-check", CancellationToken.None);
        await shell.Workflows.OpenRun("morning-check@1:1", CancellationToken.None);
        await Until(window, () => shell.Workflows.Run.Groups.Count > 0 && Visible(window, "RunGroups"), "the run step rows never showed");

        var agentGroup = Named<ItemsControl>(window, "RunGroups").GetVisualDescendants().OfType<ItemsControl>().First(ic => ic.ItemCount >= 3);
        List<Border> rows = [.. agentGroup.GetVisualDescendants().OfType<Border>().Where(b => b.Focusable && b.IsEffectivelyVisible)];
        AssertWalks(window, rows);
    });

    [Fact]
    public Task Projects_rows_walk_with_Down_Home_End_PageDown_and_PageUp() => OnUi(async () =>
    {
        Server.ProjectsAnswer = new RouteAnswer(HttpStatusCode.OK, ProjectsJson(25));
        var (window, shell) = await Connected(width: 1280, height: 600);
        shell.Projects.SetView(ProjectView.All);
        shell.Projects.SetGrouping(ProjectGrouping.None);
        shell.GoTo(PageId.Projects);
        await Until(window, () => !shell.Projects.IsLoading && Visible(window, "ProjectsList") && shell.Projects.Groups.Count == 1 && shell.Projects.Groups[0].Cards.Count == 25, "the Projects list never showed");

        List<Border> rows = [.. Named<Control>(window, "ProjectsRows").GetVisualDescendants().OfType<Border>().Where(b => string.Equals(b.Name, "ProjectRowFrame", StringComparison.Ordinal) && b.IsEffectivelyVisible)];
        Assert.Equal(25, rows.Count);
        var scroll = Named<ScrollViewer>(window, "ProjectsScroll");
        var step = Math.Max(1, (int)Math.Floor(scroll.Viewport.Height / rows[0].Bounds.Height));
        Assert.True(step > 1 && step < rows.Count - 1, "expected one screen to span more than one row and fewer than all 25");

        AssertWalks(window, rows);

        Press(window, Key.Down, PhysicalKey.ArrowDown);
        Assert.Same(rows[1], Focused(window));

        Press(window, Key.PageDown, PhysicalKey.PageDown);
        Assert.Same(rows[1 + step], Focused(window));

        Press(window, Key.PageUp, PhysicalKey.PageUp);
        Assert.Same(rows[1], Focused(window));
    });
}
