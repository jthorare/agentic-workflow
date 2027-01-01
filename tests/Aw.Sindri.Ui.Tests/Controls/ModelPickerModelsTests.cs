using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Controls;

namespace Aw.Sindri.Ui.Tests.Controls;

/// <summary>The model picker when it offers both an agent and its models, plus an empty "The order decides" choice (issue 5696 L25).</summary>
[Lane(TestLane.Unit)]
public sealed class ModelPickerModelsTests
{
    private static readonly ModelPickerPlace _empty = new("morning-check:agent", string.Empty);

    private readonly FakeSindriApi _server = new();
    private readonly List<ModelPickerSelection> _chosen = [];
    private bool _accept = true;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private ModelPickerViewModel Picker(ModelPickerPlace? place)
    {
        var picker = new ModelPickerViewModel(
            _server,
            static () => new Uri("http://127.0.0.1:7410/"),
            (selection, _) =>
            {
                _chosen.Add(selection);
                return Task.FromResult(_accept);
            },
            new ModelPickerOptions(PickModel: true, EmptyLabel: Labels.PickerOrderDecides));
        picker.Show(place);
        return picker;
    }

    [Fact]
    public void An_empty_place_shows_the_empty_label_and_selects_it()
    {
        var picker = Picker(_empty);

        Assert.Equal(
            (true, true, "The order decides", "Agent: The order decides", "The order decides. Pick another agent or model", string.Empty, "Agent and model"),
            (picker.IsShown, picker.IsOpenable, picker.Text, picker.Name, picker.Tip, picker.SelectedId, picker.Heading));
    }

    [Fact]
    public async Task Groups_offer_order_decides_and_each_agents_models_in_order()
    {
        var picker = Picker(_empty);

        await picker.Load(Token);

        Assert.Equal([string.Empty, "Antigravity", "Claude Code", "Codex"], picker.Groups.Select(static g => g.Name), StringComparer.Ordinal);
        Assert.Equal([new PickerItem(string.Empty, "The order decides")], picker.Groups[0].Items);
        Assert.Equal([new PickerItem("antigravity", "Antigravity", IsEnabled: false, "not signed in", "Models: Neon Low")], picker.Groups[1].Items);
        Assert.Equal(
            [
                new PickerItem("claude-code", "Claude Code (default)"),
                new PickerItem("claude-code\u001fhaiku", "Haiku"),
                new PickerItem("claude-code\u001fopus", "Opus"),
            ],
            picker.Groups[2].Items);
        Assert.Equal([new PickerItem("codex", "Codex", IsEnabled: true, Reason: null, "its model list could not be read")], picker.Groups[3].Items);
    }

    [Fact]
    public async Task Picking_a_model_sends_agent_and_model_and_updates_button_text()
    {
        var picker = Picker(_empty);
        await picker.Load(Token);

        await picker.Choose("claude-code", "opus", Token);

        Assert.Equal(new ModelPickerSelection("claude-code", "opus"), Assert.Single(_chosen));
        Assert.Equal(("claude-code · opus", "claude-code\u001fopus"), (picker.Text, picker.SelectedId));
    }

    [Fact]
    public async Task Picking_agent_default_or_order_decides_clears_the_model()
    {
        var picker = Picker(_empty with { Agent = "claude-code", Model = "opus", Mark = "claude-code|opus" });
        await picker.Load(Token);

        await picker.Choose("claude-code", model: null, Token);
        picker.Show(_empty with { Agent = "claude-code", Model = null, Mark = "claude-code|" });
        Assert.Equal(("claude-code", "claude-code"), (picker.Text, picker.SelectedId));

        await picker.Choose(string.Empty, model: null, Token);
        picker.Show(_empty with { Agent = string.Empty, Model = null, Mark = "|" });
        Assert.Equal(("The order decides", string.Empty), (picker.Text, picker.SelectedId));
        Assert.Equal([new ModelPickerSelection("claude-code", Model: null), new ModelPickerSelection(string.Empty, Model: null)], _chosen);
    }

    [Theory]
    [InlineData("claude-code", "opus")]
    [InlineData("antigravity", null)]
    [InlineData("antigravity", "neon-low")]
    [InlineData("claude-code", "unknown-model")]
    [InlineData("nobody", null)]
    public async Task The_same_selection_unavailable_agents_and_unknown_models_are_not_sent(string agent, string? model)
    {
        var picker = Picker(_empty with { Agent = "claude-code", Model = "opus", Mark = "claude-code|opus" });
        await picker.Load(Token);

        await picker.Choose(agent, model, Token);

        Assert.Empty(_chosen);
        Assert.Equal("claude-code · opus", picker.Text);
    }

    [Fact]
    public async Task A_refused_model_choice_restores_the_previous_text_and_an_unlisted_model_stays_shown()
    {
        var picker = Picker(_empty with { Agent = "claude-code", Model = "future-model", Mark = "claude-code|future-model" });
        await picker.Load(Token);
        Assert.Equal("claude-code · future-model", picker.Text);

        _accept = false;
        await picker.Choose("claude-code", "haiku", Token);
        Assert.Equal("claude-code · future-model", picker.Text);

        _accept = true;
        await picker.Choose("claude-code", "haiku", Token);
        Assert.Equal("claude-code · haiku", picker.Text);
    }
}
