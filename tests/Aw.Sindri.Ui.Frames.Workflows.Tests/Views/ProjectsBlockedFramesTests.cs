using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.Views.Projects;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>My work grouped by Health, with two long at-risk projects and ten without open PRs (#5226).</summary>
[Lane(TestLane.Integration)]
public sealed class ProjectsBlockedFramesTests : FrameHost
{
    private const string First = "Account recovery across regions with delegated support and enterprise identity providers";
    private const string Second = "Billing reconciliation and outstanding invoice reminders";
    private const string Mixed = "At risk: 1 of 6 PRs red, 1 with conflicts, 1 changes requested, 2 not checked yet";
    private const string Conflict = "At risk: 1 of 6 PRs blocked: 1 with conflicts, 2 not checked yet";

    private static string Served()
    {
        var list = JsonNode.Parse(GoldenFiles.Api("projects", "mixed"))!; // why: the golden is a JSON document
        var projects = list["projects"]!.AsArray(); // why: the mixed golden contains a projects array
        var template = projects[0]!; // why: Checkout rewrite is the first project
        projects.Clear();
        for (var i = 0; i < 12; i++)
        {
            var card = template.DeepClone();
            card["id"] = string.Create(CultureInfo.InvariantCulture, $"linear:project/00000000-0000-4000-8000-{i + 101:D12}");
            card["name"] = i switch
            {
                0 => First,
                1 => Second,
                _ => string.Create(CultureInfo.InvariantCulture, $"Warehouse migration, region {i - 1}"),
            };
            card["target"] = i < 2 ? "2024-09-25" : null;
            if (i < 2)
            {
                var truth = card["truth"]!; // why: the template includes Checkout rewrite's truth object
                truth["health"] = new JsonObject { ["level"] = "atRisk", ["blocked"] = 2 - i, ["reason"] = i == 0 ? Mixed : Conflict };
                truth["openPrs"] = Pulls(i);
            }

            projects.Add(card);
        }

        return list.ToJsonString();
    }

    private static JsonArray Pulls(int project)
    {
        var pulls = new JsonArray();
        for (var i = 0; i < 6; i++)
        {
            var number = (project * 6) + i + 1;
            pulls.Add(new JsonObject
            {
                ["url"] = string.Create(CultureInfo.InvariantCulture, $"https://github.com/acme/store/pull/{number}"),
                ["repo"] = "acme/store",
                ["number"] = number,
                ["title"] = "Update region settings",
                ["state"] = i switch { 0 when project == 0 => "ciRed", 1 => "waiting", 2 or 3 => "unknown", _ => "ready" },
                ["decidedAt"] = project == 0 && i == 0 ? "2025-12-31T00:00:00.0000000Z" : null,
                ["waitingOn"] = i == 1 ? "Mira" : null,
            });
        }

        return pulls;
    }

    private static double Left(Control control, Visual ancestor) => control.TranslatePoint(default, ancestor)?.X ?? double.NaN;

    [Theory]
    [InlineData(1728)]
    [InlineData(1000)]
    public Task Blocked_counts_stay_beside_PR_totals_and_clear_of_names_and_targets(int width) => OnUi(async () =>
    {
        Server.ProjectsAnswer = new RouteAnswer(HttpStatusCode.OK, Served());
        var (window, shell) = await Connected(width: width, height: 1000);
        window.RequestedThemeVariant = ThemeVariant.Dark;
        shell.Projects.SetView(ViewModels.Projects.ProjectView.MyWork);
        shell.GoTo(PageId.Projects);
        await Until(window, () => !shell.Projects.IsLoading && shell.Projects.HasRows, "Projects never drew its rows");
        Frame(window, string.Create(CultureInfo.InvariantCulture, $"projects-blocked-{width}"), prefix: string.Empty);

        var rows = window.GetVisualDescendants().OfType<ProjectRow>().Where(r => r.IsEffectivelyVisible).ToList();
        var first = rows.First(r => Named<TextBlock>(r, "ProjectRowNameText").Text == First);
        var second = rows.First(r => Named<TextBlock>(r, "ProjectRowNameText").Text == Second);
        var empty = rows.First(r => Named<TextBlock>(r, "ProjectRowNameText").Text == "Warehouse migration, region 1");
        Assert.False(Visible(empty, "ProjectRowBlocked"));
        Assert.Equal(Left(Named<TextBlock>(empty, "ProjectRowNameText"), window), Left(Named<TextBlock>(first, "ProjectRowNameText"), window));
        var start = CheckRow(first, "2 blocked", Mixed);
        Assert.Equal(start, CheckRow(second, "1 blocked", Conflict));
    });

    private static double CheckRow(ProjectRow row, string count, string breakdown)
    {
        Assert.True(Visible(row, "ProjectRowBlocked"), "the row needs a visible blocked count beside the PR total");
        var blocked = Named<TextBlock>(row, "ProjectRowBlocked");
        var name = Named<TextBlock>(row, "ProjectRowNameText");
        var prs = Named<Border>(row, "ProjectRowPrs");
        var target = Named<TextBlock>(row, "ProjectRowTarget");
        Assert.Equal(count, blocked.Text);
        Assert.Equal(breakdown, ToolTip.GetTip(blocked) as string);
        Assert.True(Left(name, row) + name.Bounds.Width <= Left(prs, row) + 0.5);
        Assert.InRange(Left(blocked, prs), -0.5, prs.Bounds.Width - blocked.Bounds.Width + 0.5);
        Assert.Contains(prs.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && t.Text == "6");
        Assert.Contains(row.GetVisualDescendants().OfType<Ellipse>(), dot => dot.Classes.Contains("health") && dot.IsEffectivelyVisible && dot.Bounds.Width > 0 && Left(dot, row) + dot.Bounds.Width <= Left(prs, row));
        Assert.True(target.IsEffectivelyVisible);
        Assert.Equal("Sep 25 passed", target.Text);
        Assert.DoesNotContain(target.TextLayout.TextLines, line => line.HasCollapsed);
        Assert.DoesNotContain(blocked.TextLayout.TextLines, line => line.HasCollapsed);
        var words = row.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text);
        Assert.Contains("Mira", words, StringComparer.Ordinal);
        Assert.DoesNotContain(breakdown, words, StringComparer.Ordinal);
        return Left(blocked, row);
    }
}
