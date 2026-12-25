using System.Globalization;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.Views.Agents;

namespace Aw.Sindri.Ui.Frames.Tests.Views;

/// <summary>Monitoring eight sessions of the same provider and repository in the dark desktop window (#2811).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class AgentsMonitoringTests : FrameHost
{
    private const string Folder = "/work/synthetic/observatory/experiments/long-running-observations/checkout/southern-hemisphere/web";
    private const string Reference = "codex/bbbbbbbb-0000-4000-8000-000000000002";

    private static RouteAnswer Sessions(bool mixed)
    {
        var answer = RouteAnswer.Api("sessions", "fixture-three-providers");
        var body = JsonNode.Parse(answer.Body)!; // why: the golden is a JSON object
        var sample = body["sessions"]![1]!; // why: second row is Codex in Warp
        var rows = new JsonArray();
        for (var i = 0; i < 8; i++)
        {
            var row = sample.DeepClone();
            var id = string.Create(CultureInfo.InvariantCulture, $"bbbbbbbb-0000-4000-8000-{i:000000000000}");
            row["ref"] = "codex/" + id;
            row["id"] = id;
            row["pid"] = 410 + i;
            row["asking"] = null;
            row["state"] = i < 4 ? "unknown" : i < 7 ? "idle" : "running";
            row["estimated"] = i is >= 4 and < 7;
            row["stateSource"] = i is >= 4 and < 7 ? "transcript" : "record";
            row["startedAt"] = string.Create(CultureInfo.InvariantCulture, $"2026-10-16T11:0{i}:00.0000000Z");
            row["title"] = i == 7 ? "Check sky map" : null;
            if (!mixed || i != 7)
            {
                var host = row["host"]!; // why: the sample has a host
                host["kind"] = "unknown";
                host["label"] = "unknown";
                host["terminal"] = null;
            }

            rows.Add(row);
        }

        body["sessions"] = rows;
        body["counts"] = new JsonObject { ["live"] = 8, ["asking"] = 0, ["outsideWorkflow"] = 8 };
        return answer with { Body = body.ToJsonString() };
    }

    private static IEnumerable<string> Words(Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? string.Empty);

    [Theory]
    [InlineData(1728, false)]
    [InlineData(1000, false)]
    [InlineData(1728, true)]
    [InlineData(1000, true)]
    public Task One_group_explains_missing_locations_and_preserves_the_known_terminal(int width, bool mixed) => OnUi(async () =>
    {
        Server.SessionAnswer = Sessions(mixed);
        var (window, shell) = await Connected(width: width, height: 1000);
        window.RequestedThemeVariant = ThemeVariant.Dark;
        shell.GoTo(PageId.Agents);
        await Until(window, () => shell.Agents.Groups.Count > 0);
        shell.Agents.Groups.Single(g => string.Equals(g.Name, Labels.OtherGroup, StringComparison.Ordinal)).Toggle();
        Settle(window);

        Frame(window, string.Create(CultureInfo.InvariantCulture, $"list-{width}-mixed-{mixed}"), "agents-monitoring-");
        var page = window.GetVisualDescendants().OfType<AgentsPage>().Single();
        var rows = page.GetVisualDescendants().OfType<SessionRow>().ToList();
        Assert.Equal(8, rows.Count);
        Assert.Equal(mixed, shell.Agents.ShowsWhere);
        Assert.Contains(mixed ? "Other (7)" : "Other (8)", Words(page), StringComparer.Ordinal);
        if (mixed)
        {
            Assert.Contains("Working (1)", Words(page), StringComparer.Ordinal);
        }
        Assert.DoesNotContain(rows.SelectMany(Words), word => string.Equals(word, "unknown", StringComparison.OrdinalIgnoreCase));
        if (mixed)
        {
            _ = Assert.Single(rows, row => Words(row).Contains("Warp", StringComparer.Ordinal));
        }
        else
        {
            _ = Assert.Single(Words(page), word => word.Contains("location", StringComparison.OrdinalIgnoreCase));
        }

        Assert.Equal(3, rows.Count(row => Visible(row, "SessionRowEstimated")));
        Assert.Contains("Working", rows.SelectMany(Words), StringComparer.Ordinal);
        var names = rows.Select(row => string.Join(' ', Words(Named<Button>(row, "SessionRowOpen")))).ToList();
        Assert.Contains(names, name => name.Contains("Check sky map", StringComparison.Ordinal));
        Assert.DoesNotContain(names, name => name.Contains("pid-", StringComparison.Ordinal) || name.Contains("bbbbbbbb", StringComparison.Ordinal));
        Assert.Equal(8, names.Distinct(StringComparer.Ordinal).Count());
        Assert.All(rows, CheckSpacing);
    });

    private static void CheckSpacing(SessionRow row)
    {
        var agent = Named<Button>(row, "SessionRowOpen");
        var repo = Named<Border>(row, "SessionRowRepo");
        var chip = Named<Border>(row, "SessionRowChip");
        Assert.Contains("web", Words(repo), StringComparer.Ordinal);
        var left = agent.TranslatePoint(default, row)!.Value.X; // why: mounted row
        var column = repo.TranslatePoint(default, row)!.Value.X; // why: the repo is mounted in this row
        Assert.InRange(left - chip.TranslatePoint(default, row)!.Value.X, 1, 240); // why: the chip is mounted in this row
        Assert.InRange(column - left, 1, 360);
        Assert.InRange(column + repo.Bounds.Width, 1, row.Bounds.Width + 1);
    }

    [Theory]
    [InlineData(1728)]
    [InlineData(1000)]
    public Task Untitled_sheet_shows_a_wrapped_directory_and_copy_before_expanding_details(int width) => OnUi(async () =>
    {
        var answer = RouteAnswer.Api("sessions-id", "codex-hook");
        var body = JsonNode.Parse(answer.Body)!; // why: golden API response
        body["cwd"] = Folder;
        Server.SessionOneBody = (_, _) => answer with { Body = body.ToJsonString() };
        var (window, shell) = await Connected(width: width, height: 1000);
        window.RequestedThemeVariant = ThemeVariant.Dark;
        shell.GoTo(PageId.Agents);
        Settle(window);
        shell.Agents.RequestOpen(new SessionOpenRequestedEventArgs(new DeepLink(DeepLinkKind.Session, Reference)));
        await Until(window, () => shell.IsSheetShown && shell.AgentSheet.Phase == FramePhase.Shown);
        Settle(window);

        Frame(window, string.Create(CultureInfo.InvariantCulture, $"sheet-{width}"), "agents-monitoring-");
        var sheet = Named<Border>(window, "Sheet");
        var details = Named<Expander>(sheet, "SessionDetails");
        Assert.False(details.IsExpanded);
        var path = Assert.Single(sheet.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && string.Equals(t.Text, Folder, StringComparison.Ordinal));
        Assert.Equal(TextWrapping.Wrap, path.TextWrapping);
        Assert.True(path.Bounds.Width <= sheet.Bounds.Width);
        Assert.Contains(sheet.GetVisualDescendants().OfType<Button>(), button => button.IsEffectivelyVisible && button.IsEnabled && Words(button).Contains("Copy working directory", StringComparer.Ordinal));
        var title = Named<TextBlock>(sheet, "SheetSubjectText");
        Assert.DoesNotContain("bbbbbbbb", title.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("mono", title.Classes, StringComparer.Ordinal);
        details.IsExpanded = true;
        Settle(window);
        Assert.DoesNotContain("record", Words(details), StringComparer.Ordinal);
        Assert.Empty(Words(details).Where(word => string.Equals(word, "warp", StringComparison.OrdinalIgnoreCase)).Skip(1));
    });
}
