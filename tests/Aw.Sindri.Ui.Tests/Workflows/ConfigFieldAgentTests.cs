using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>A run_agent step's settings offer the agents in a list, and a step that names none reads "The order decides" (issue 5696). The fields are the ones the API golden serves.</summary>
[Lane(TestLane.Unit)]
public sealed class ConfigFieldAgentTests
{
    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ConfigFieldViewModel> Field(string name)
    {
        _f.Server.WorkflowBlocksAnswer = RouteAnswer.Api("workflows-blocks", "listed");
        var page = await _f.Shown(Token);
        await page.OpenWorkflow(Slug, Token);
        Assert.True(page.Runs.Graph!.SelectNode("agent"));   // the golden's run_agent step names no agent
        await page.OpenSettings(Token);
        return page.Editor.Fields.Single(f => string.Equals(f.Name, name, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_step_that_names_no_agent_shows_that_the_order_decides()
    {
        var agent = await Field("agent");

        Assert.True(agent.HasPresets);
        Assert.Equal("The order decides", agent.SelectedPreset?.Label);
        Assert.False(agent.IsRawVisible);
        Assert.False(agent.IsChanged);
    }

    [Fact]
    public async Task An_agent_the_list_does_not_name_is_shown_and_kept()
    {
        var agent = await Field("agent");

        agent.Text = "someone-else";

        Assert.Null(agent.SelectedPreset);
        Assert.False(agent.IsClosedList);
        Assert.Equal("someone-else", agent.Text);
    }

    [Fact]
    public async Task The_model_is_a_free_text_field()
    {
        var model = await Field("model");

        Assert.Equal("Model", model.Caption);
        Assert.False(model.HasPresets);
        Assert.True(model.IsRawVisible);
    }
}
