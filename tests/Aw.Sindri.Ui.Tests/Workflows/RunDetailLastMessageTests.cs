using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>Issue 6762: the run page shows what an ended agent step said last.</summary>
[Lane(TestLane.Unit)]
public sealed class RunDetailLastMessageTests
{
    private const string Step = RunId + " agent 0";

    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private void Say(string state, string? text = null, bool cut = false) =>
        _f.Server.StepMessageAnswers[Step] = new RouteAnswer(HttpStatusCode.OK, JsonSerializer.Serialize(new { state, node = "agent", item = 0, title = "Look for drift", text, cut }));

    private async Task<(WorkflowsPageViewModel Page, NodeRunViewModel Agent)> Opened(string run = "finished")
    {
        _f.ServeRun(run);
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        await page.OpenRun(RunId, Token);
        return (page, Agent(page));
    }

    private static NodeRunViewModel Agent(WorkflowsPageViewModel page) => page.Run.Groups.Single(static g => g.Node == "agent").Runs[0];

    [Fact]
    public async Task An_ended_agent_step_shows_its_last_message()
    {
        Say("said", "Which export format do you want?\n- CSV\n- JSON");

        var (page, agent) = await Opened();

        Assert.Equal(("Which export format do you want?\n- CSV\n- JSON", false), (agent.LastMessage!.Text, agent.LastMessage.HasNote));
        Assert.False(page.Run.Groups.Single(static g => g.Node == "start").Runs[0].HasLastMessage);
    }

    [Theory]
    [InlineData("agent-waiting")]
    [InlineData("agent-taken-over")]
    public async Task While_the_agent_works_there_is_no_block_and_no_read(string run)
    {
        var (_, agent) = await Opened(run);

        Assert.False(agent.HasLastMessage);
        Assert.Empty(_f.Server.StepMessageCalls);
    }

    [Theory]
    [InlineData("missing", Labels.StepMessageMissing)]
    [InlineData("unrecorded", Labels.StepMessageUnrecorded)]
    public async Task Without_a_message_one_sentence_says_why(string state, string sentence)
    {
        Say(state);

        var (_, agent) = await Opened();

        Assert.Equal((false, sentence, false), (agent.LastMessage!.HasText, agent.LastMessage.NoteText, agent.LastMessage.CanLoad));
    }

    [Fact]
    public async Task A_cut_message_says_that_only_the_end_shows()
    {
        Say("said", "...the end", cut: true);

        var (_, agent) = await Opened();

        Assert.Equal(("...the end", Labels.StepMessageCut), (agent.LastMessage!.Text, agent.LastMessage.NoteText));
    }

    [Fact]
    public async Task Another_read_of_the_run_keeps_the_message_and_does_not_ask_again()
    {
        Say("said", "Done.");
        var (page, agent) = await Opened();
        var shown = agent.LastMessage;

        await page.OpenRun(RunId, Token);

        Assert.NotNull(shown);
        Assert.Same(shown, Agent(page).LastMessage);
        Assert.Equal([Step], _f.Server.StepMessageCalls);
    }

    [Fact]
    public async Task Another_runs_page_never_shows_the_message_kept_for_this_one()
    {
        const string Next = "morning-check@1:2";
        Say("said", "From the first run.");
        var (page, agent) = await Opened();
        Assert.Equal("From the first run.", agent.LastMessage!.Text);
        _f.Server.WorkflowRunAnswers[Next] = new RouteAnswer(HttpStatusCode.OK, RouteAnswer.Api("workflow-runs-run", "finished").Body.Replace(RunId, Next, StringComparison.Ordinal));
        _f.Server.StepMessageAnswers[Next + " agent 0"] = new RouteAnswer(HttpStatusCode.OK, """{"state":"said","node":"agent","item":0,"title":"Look for drift","text":"From the next run.","cut":false}""");

        await page.OpenRun(Next, Token);

        Assert.Equal(Next, page.Run.Id);
        Assert.Equal("From the next run.", Agent(page).LastMessage?.Text);
        Assert.Equal([Step, Next + " agent 0"], _f.Server.StepMessageCalls);
    }

    [Fact]
    public async Task A_failed_read_can_be_asked_for_again()
    {
        _f.Server.StepMessageAnswers[Step] = RouteAnswer.Problem(HttpStatusCode.InternalServerError, "SND-INTERNAL-001", "it broke");
        var (_, agent) = await Opened();
        Assert.Equal((true, true, Labels.WfTryAgain), (agent.LastMessage!.HasNote, agent.LastMessage.CanLoad, agent.LastMessage.LoadText));

        Say("said", "Done.");
        await agent.LastMessage.Load(Token);

        Assert.Equal(("Done.", false, false), (agent.LastMessage.Text, agent.LastMessage.HasNote, agent.LastMessage.CanLoad));
    }

    [Fact]
    public async Task The_agents_text_is_drawn_without_hidden_characters()
    {
        Say("said", "safe\u202E\u001b[31m text");

        var (_, agent) = await Opened();

        Assert.Equal("safe text", agent.LastMessage!.Text);
    }
}
