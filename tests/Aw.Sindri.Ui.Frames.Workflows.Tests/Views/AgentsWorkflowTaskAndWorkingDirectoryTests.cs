using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.Views;
using Aw.Sindri.Ui.Views.Agents;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>The task stays near the repo and the entire directory fits above the actions (#2811).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class AgentsWorkflowTaskAndWorkingDirectoryTests : FrameHost
{
    [Theory]
    [InlineData(1000)]
    [InlineData(1728)]
    public Task The_workflow_task_is_readable_next_to_the_repository(int width) => OnUi(async () =>
    {
        var answer = RouteAnswer.Api("sessions", "fixture-three-providers");
        var body = JsonNode.Parse(answer.Body)!; // why: golden list of three sessions
        var row = body["sessions"]![2]!; // why: the third session runs a build
        row["repo"] = "observatory";
        row["title"] = "Sky map";
        body["sessions"] = new JsonArray(row.DeepClone());
        Server.SessionAnswer = answer with { Body = body.ToJsonString() };
        var (window, shell) = await Connected(width: width, height: 1000);
        shell.GoTo(PageId.Agents);
        await Until(window, () => shell.Agents.Groups.Count > 0);
        Settle(window);

        var session = window.GetVisualDescendants().OfType<SessionRow>().Single();
        var repo = Named<Border>(session, "SessionRowRepo").GetVisualDescendants().OfType<TextBlock>().Single();
        var task = Named<TextBlock>(session, "SessionRowStep");
        Assert.Equal("observatory", repo.Text);
        Assert.Equal("On a workflow step · build · attempt 2", task.Text);
        Fits(repo, session);
        Fits(task, session);
        var end = repo.TranslatePoint(new Point(repo.TextLayout.Width, 0), session)!.Value.X; // why: descendant of session
        var start = task.TranslatePoint(default, session)!.Value.X; // why: descendant of session
        Assert.InRange(start - end, 0, 200);
    });

    [Theory]
    [InlineData(1000)]
    [InlineData(1728)]
    public Task A_long_directory_wraps_in_full_above_the_open_and_copy_actions(int width) => OnUi(async () =>
    {
        const string reference = "codex/bbbbbbbb-0000-4000-8000-000000000002";
        var path = "/work/" + string.Concat(Enumerable.Repeat("observatory/southern-hemisphere/", 6)) + "web";
        var answer = RouteAnswer.Api("sessions-id", "codex-hook");
        var body = JsonNode.Parse(answer.Body)!; // why: golden session
        body["cwd"] = path;
        Server.SessionOneBody = (_, _) => answer with { Body = body.ToJsonString() };
        var (window, shell) = await Connected(width: width, height: 1000);
        shell.GoTo(PageId.Agents);
        shell.Agents.RequestOpen(new SessionOpenRequestedEventArgs(new DeepLink(DeepLinkKind.Session, reference)));
        await Until(window, () => shell.IsSheetShown && shell.AgentSheet.Phase == FramePhase.Shown);
        Settle(window);

        var sheet = Named<Border>(window, "Sheet");
        var text = Named<TextBlock>(sheet, "SessionDirectoryPath");
        Assert.Equal(path, text.Text);
        Assert.True(text.TextLayout.TextLines.Count > 1);
        Fits(text, sheet);
        var bottom = text.TranslatePoint(new Point(0, text.TextLayout.Height), sheet)!.Value.Y; // why: descendant of sheet
        var open = Named<Button>(sheet, "SessionDirectoryOpen");
        Assert.True(open.IsEffectivelyVisible && open.IsEffectivelyEnabled);
        Assert.True(open.TranslatePoint(default, sheet)?.Y >= bottom);
        Assert.True(Named<Button>(sheet, "SessionDirectoryCopy").TranslatePoint(default, sheet)?.Y >= bottom);
    });

    [Theory]
    [InlineData("https://example.invalid/")]
    [InlineData("file:///tmp/example")]
    [InlineData("//server/share")]
    [InlineData("relative/path")]
    [InlineData("/Applications/Synthetic.app")]
    [InlineData("/Applications/Synthetic.app/.")]
    [InlineData("/Applications/Synthetic.app/Contents/..")]
    [InlineData("/Applications/Synthetic.APP///")]
    [InlineData(@"/\server.invalid/share")]
    [InlineData(@"\/server.invalid/share")]
    public void Open_only_accepts_local_folder_paths(string path) => Assert.Null(AvaloniaLauncher.LocalFolderPath(path));

    [Fact]
    public void Open_normalizes_an_ordinary_folder()
    {
        var expected = Path.GetFullPath("synthetic work");
        Assert.Equal(expected, AvaloniaLauncher.LocalFolderPath(Path.Combine(expected, "child", "..")));
    }

    private static void Fits(TextBlock text, Control parent)
    {
        Assert.True(text.IsEffectivelyVisible);
        Assert.False(text.TextLayout.TextLines.Any(line => line.HasCollapsed), text.Text + " is trimmed");
        Assert.InRange(text.TextLayout.WidthIncludingTrailingWhitespace, 1, text.Bounds.Width + 0.5);
        Assert.InRange(text.TextLayout.Height, 1, text.Bounds.Height + 0.5);
        var origin = text.TranslatePoint(default, parent)!.Value; // why: the text is a descendant
        Assert.InRange(origin.X, 0, parent.Bounds.Width - text.TextLayout.Width + 0.5);
        Assert.InRange(origin.Y, 0, parent.Bounds.Height - text.TextLayout.Height + 0.5);
    }
}
