using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.Views.Agents;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>Same repository and provider with neither a title nor a start time (#2811).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class AgentsSameRepoTerminalLabelsWithoutStartTests : FrameHost
{
    [Theory]
    [InlineData(1000)]
    [InlineData(1728)]
    public Task Distinguishes_the_tmux_sessions_in_the_agent_buttons(int width) => OnUi(async () =>
    {
        var answer = RouteAnswer.Api("sessions", "fixture-three-providers");
        var body = JsonNode.Parse(answer.Body)!; // why: the golden always has three sessions
        var list = body["sessions"]!.AsArray(); // why: guaranteed by the fixture
        list.RemoveAt(2);
        var first = list[0]!; // why: Claude Code in tmux
        first["startedAt"] = first["title"] = first["lane"] = first["worktree"] = null;
        var second = first.DeepClone();
        second["id"] = "other";
        second["ref"] = "claude-code/other";
        second["host"]!["session"] = "release"; // why: cloned tmux host
        list[1] = second;
        Server.SessionAnswer = answer with { Body = body.ToJsonString() };
        var (window, shell) = await Connected(width: width, height: 1000);
        shell.GoTo(PageId.Agents);
        await Until(window, () => shell.Agents.Groups.Count > 0);
        Settle(window);

        var rows = window.GetVisualDescendants().OfType<SessionRow>().ToList();
        Assert.All(rows, CheckTextFitsWithoutOverlap);
        var names = rows.SelectMany(row => Named<Button>(row, "SessionRowOpen")
            .GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text)).ToList();
        Assert.Contains("api · main %3", names, StringComparer.Ordinal);
        Assert.Contains("api · release %3", names, StringComparer.Ordinal);
    });

    private static void CheckTextFitsWithoutOverlap(SessionRow row)
    {
        var right = 0.0;
        foreach (var name in new[] { "SessionRowChip", "SessionRowOpen", "SessionRowRepo" })
        {
            var cell = Named<Control>(row, name);
            var words = cell.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)).ToList();
            Assert.NotEmpty(words);
            foreach (var text in words)
            {
                Assert.False(text.TextLayout.TextLines.Any(line => line.HasCollapsed), text.Text + " is trimmed");
                var width = text.TextLayout.WidthIncludingTrailingWhitespace;
                Assert.InRange(width, 1, text.Bounds.Width + 0.5);
                var left = text.TranslatePoint(default, row)!.Value.X; // why: all glyphs are descendants of the same row
                Assert.InRange(left, right, row.Bounds.Width - width + 0.5);
                right = left + width;
            }
        }
    }
}
