using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.Views.Agents;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>The sheet before and after expanding Details on a host without Focus (#2811).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class AgentsSheetRepoWorktreeStatusDurationPidAndFocusSupportTests : FrameHost
{
    [Theory]
    [InlineData(1000)]
    [InlineData(1728)]
    public Task Shows_context_and_elapsed_time_under_the_title_and_pid_in_details(int width) => OnUi(async () =>
    {
        var answer = RouteAnswer.Api("sessions-id", "claude-tmux");
        var body = JsonNode.Parse(answer.Body)!; // why: the golden has a session
        body["session"]!["since"] = "2026-10-11T11:56:00.0000000Z"; // why: four minutes before the fixture clock
        Server.SessionOneBody = (_, _) => answer with { Body = body.ToJsonString() };
        Server.SessionAnswer = RouteAnswer.Api("sessions", "fixture-three-providers");
        var (window, shell) = await Connected(width: width, height: 1000);
        shell.GoTo(PageId.Agents);
        await Until(window, () => shell.Agents.Groups.Count > 0);
        Settle(window);
        var working = window.GetVisualDescendants().OfType<SessionRow>().Single(r => r.DataContext is SessionRowViewModel { IsWorking: true });
        var dot = Assert.IsType<ISolidColorBrush>(Named<TextBlock>(working, "SessionRowGlyph").Foreground, exactMatch: false).Color;
        const string reference = "claude-code/aaaaaaaa-0000-4000-8000-000000000001";
        shell.Agents.RequestOpen(new SessionOpenRequestedEventArgs(new DeepLink(DeepLinkKind.Session, reference)));
        await Until(window, () => shell.IsSheetShown && shell.AgentSheet.Phase == FramePhase.Shown);
        Settle(window);

        var sheet = Named<Border>(window, "Sheet");
        CheckHeader(sheet, dot);
        Assert.False(Named<Button>(sheet, "SessionFocus").IsEffectivelyVisible);
        Assert.DoesNotContain("111", Words(sheet), StringComparer.Ordinal);
        var details = Named<Expander>(sheet, "SessionDetails");
        details.IsExpanded = true;
        Settle(window);
        Assert.Contains("Process", Words(details), StringComparer.Ordinal);
        Assert.Contains("111", Words(details), StringComparer.Ordinal);
    });

    private static void CheckHeader(Border sheet, Color rowColor)
    {
        var title = Named<TextBlock>(sheet, "SheetSubjectText");
        var subtitle = Named<TextBlock>(sheet, "SessionRepoWorktreeSubtitle");
        Assert.True(subtitle.IsEffectivelyVisible);
        Assert.Equal("Claude Code · Repo api · Worktree ideas · Branch unavailable", subtitle.Text);
        Assert.Equal("private title", title.Text);
        _ = Assert.Single(Words(sheet), word => string.Equals(word, "private title", StringComparison.Ordinal));
        Assert.DoesNotContain("mono", title.Classes, StringComparer.Ordinal);
        Assert.True(subtitle.TranslatePoint(default, sheet)?.Y > title.TranslatePoint(default, sheet)?.Y);
        var glyph = Named<TextBlock>(sheet, "SessionStateDot");
        Assert.True(glyph.IsEffectivelyVisible);
        Assert.Equal(rowColor, Assert.IsType<ISolidColorBrush>(glyph.Foreground, exactMatch: false).Color);
        var line = Named<WrapPanel>(sheet, "SessionStatusLine");
        Assert.Contains("Working", Words(line), StringComparer.Ordinal);
        Assert.Contains("In this status for 4m", Words(line), StringComparer.Ordinal);
        var time = Named<Border>(line, "SessionInStatus");
        Assert.True(time.Bounds.Left > Named<Border>(line, "SessionState").Bounds.Left);
        Assert.True(time.Bounds.Top < Named<Border>(line, "SessionState").Bounds.Bottom);
    }

    private static IEnumerable<string?> Words(Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text);
}
