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
using Aw.Sindri.Ui.ViewModels.Projects;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Projects;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>Child-control focus and Enter inside a Projects row: ProjectRowDetails keeps Enter for its flyout and updates SelectedId so Down moves from its row (#2951).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class ProjectsRowChildKeysTests : FrameHost
{
    private const string Reason = "Off track: 1 of 1 PR blocked: 1 with conflicts";

    private static string ServedThreeWithMiddleBreakdown()
    {
        var doc = JsonNode.Parse(GoldenFiles.Api("projects", "mixed"))!.AsObject();   // why: the golden is a JSON object
        var template = doc["projects"]!.AsArray()[0]!;   // why: the golden holds at least one project
        var projects = new JsonArray();
        var start = DateTimeOffset.Parse("2025-12-31T23:59:00Z", CultureInfo.InvariantCulture);
        for (var i = 1; i <= 3; i++)
        {
            var item = template.DeepClone();
            item["id"] = string.Create(CultureInfo.InvariantCulture, $"linear:project/00000000-0000-4000-8000-{i:D12}");
            item["name"] = string.Create(CultureInfo.InvariantCulture, $"Project {i:D2}");
            item["state"] = "inProgress";
            item["finishedAt"] = null;
            item["lastActivity"] = start.AddMinutes(-i).ToString("O", CultureInfo.InvariantCulture);
            if (i == 2)
            {
                var truth = item["truth"]!;   // why: the mixed golden project includes its truth object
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
            }

            projects.Add(item);
        }

        doc["projects"] = projects;
        doc["finished"] = new JsonArray();   // why: the golden's finished and hidden projects reuse ids these made-up projects take
        doc["hidden"] = new JsonArray();
        return doc.ToJsonString();
    }

    private async Task<(Window Window, ShellViewModel Shell, List<ProjectRow> Rows)> OnProjects()
    {
        Server.ProjectsAnswer = new RouteAnswer(HttpStatusCode.OK, ServedThreeWithMiddleBreakdown());
        var (window, shell) = await Connected(width: 1280, height: 700);
        shell.Projects.SetView(ProjectView.All);
        shell.Projects.SetGrouping(ProjectGrouping.None);
        shell.GoTo(PageId.Projects);
        await Until(window, () => !shell.Projects.IsLoading && Visible(window, "ProjectsList") && shell.Projects.Groups.Count == 1 && shell.Projects.Groups[0].Cards.Count == 3, "the Projects list never showed");
        List<ProjectRow> rows = [.. Named<Control>(window, "ProjectsRows").GetVisualDescendants().OfType<ProjectRow>().Where(r => r.IsEffectivelyVisible)];
        Assert.Equal(3, rows.Count);
        return (window, shell, rows);
    }

    [Fact]
    public Task Enter_on_ProjectRowDetails_opens_the_flyout_without_opening_the_sheet_even_when_a_row_is_selected() => OnUi(async () =>
    {
        var (window, shell, rows) = await OnProjects();
        var middleFrame = Named<Border>(rows[1], "ProjectRowFrame");
        Assert.True(middleFrame.Focus(NavigationMethod.Tab));
        Settle(window);
        Assert.Equal(((ProjectCardViewModel)rows[1].DataContext!).Id, shell.Projects.SelectedId);   // why: the row's DataContext is a ProjectCardViewModel

        var details = Named<Button>(rows[1], "ProjectRowDetails");
        Assert.True(details.IsEffectivelyVisible);
        var flyout = Assert.IsType<Flyout>(details.Flyout);
        Assert.True(details.Focus(NavigationMethod.Tab));
        Settle(window);

        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, keySymbol: null);
        await Until(window, () => flyout.IsOpen, "Enter on ProjectRowDetails never opened its flyout");

        Assert.False(shell.IsSheetOpen);
        flyout.Hide();
        Settle(window);
    });

    [Fact]
    public Task Focusing_ProjectRowDetails_on_another_row_updates_SelectedId_so_Down_moves_from_that_row() => OnUi(async () =>
    {
        var (window, shell, rows) = await OnProjects();
        var firstFrame = Named<Border>(rows[0], "ProjectRowFrame");
        Assert.True(firstFrame.Focus(NavigationMethod.Tab));
        Settle(window);
        Assert.Equal(((ProjectCardViewModel)rows[0].DataContext!).Id, shell.Projects.SelectedId);   // why: the row's DataContext is a ProjectCardViewModel

        var middleDetails = Named<Button>(rows[1], "ProjectRowDetails");
        Assert.True(middleDetails.Focus(NavigationMethod.Tab));
        Settle(window);
        Assert.Equal(((ProjectCardViewModel)rows[1].DataContext!).Id, shell.Projects.SelectedId);   // why: the row's DataContext is a ProjectCardViewModel

        window.KeyPress(Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, keySymbol: null);
        Settle(window);

        Assert.Same(Named<Border>(rows[2], "ProjectRowFrame"), window.FocusManager?.GetFocusedElement());
    });
}
