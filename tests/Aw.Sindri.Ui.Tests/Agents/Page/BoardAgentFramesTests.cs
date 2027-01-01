using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Tests.Agents.Page;

/// <summary>The same running session before and after the card link reaches the collector's row.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardAgentFramesTests : FrameHost
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task Home_and_Agents_show_the_linked_work(bool linked) => OnUi(async () =>
    {
        var list = AgentsPageFixture.Edited(body =>
        {
            var row = AgentsPageFixture.Row(body, "claude-code/");
            row["title"] = linked ? "PR #42 Fix the export" : null;
            row["boardAgent"] = linked;
            row["worktree"] = ".claude/worktrees/sindri-open-LCH-00000000000000000000000000000042";
        });
        Server.SessionAnswer = new RouteAnswer(HttpStatusCode.OK, list.ToJsonString());
        Server.NeedsYouView = RouteAnswer.Api("needs-you", "empty");
        var (window, shell) = await Connected(width: 1280, height: 820);
        var state = linked ? "linked" : "unlinked";
        await Until(window, () => shell.Queue.Groups.Count > 0 && (!linked || shell.Queue.RunRows.Count > 0), "Home did not read the queue");
        Frame(window, "card-home-" + state);

        shell.GoTo(PageId.Agents);
        await Until(window, () => shell.Agents.Drawn > 0, "Agents did not load");
        var agent = shell.Agents.Groups.SelectMany(g => g.Rows).Single(r => r.Ref.StartsWith("claude-code/", StringComparison.Ordinal));
        Assert.Equal(linked, string.Equals(agent.TitleText, "PR #42 Fix the export", StringComparison.Ordinal));
        Frame(window, "card-agents-" + state);
    });
}
