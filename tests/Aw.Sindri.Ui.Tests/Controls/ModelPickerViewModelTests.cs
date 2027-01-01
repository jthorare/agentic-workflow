using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Controls;

namespace Aw.Sindri.Ui.Tests.Controls;

/// <summary>The model picker by itself (issue 5696): what the button says, what the list offers, and what a choice does.</summary>
[Lane(TestLane.Unit)]
public sealed class ModelPickerViewModelTests
{
    private static readonly ModelPickerPlace _claude = new("crd_1", "claude-code", Mark: "ses_0|");

    private readonly FakeSindriApi _server = new();
    private readonly List<string> _chosen = [];
    private readonly TaskCompletionSource<bool> _answer = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private ModelPickerViewModel Picker(ModelPickerPlace? place)
    {
        var picker = new ModelPickerViewModel(_server, static () => new Uri("http://127.0.0.1:7410/"), (agent, _) =>
        {
            _chosen.Add(agent);
            return _answer.Task;
        });
        picker.Show(place);
        return picker;
    }

    [Theory]
    [InlineData(null, "claude-code")]
    [InlineData("opus", "claude-code · opus")]
    public void The_button_names_the_agent_and_its_model_when_it_is_known(string? model, string text)
    {
        var picker = Picker(_claude with { Model = model });

        Assert.Equal((true, true, text, "Agent: " + text, text + ". Pick another agent"), (picker.IsShown, picker.IsOpenable, picker.Text, picker.Name, picker.Tip));
    }

    [Fact]
    public void Nothing_shows_where_no_agent_sits()
    {
        var picker = Picker(_claude);
        Assert.True(picker.IsShown);

        picker.Show(place: null);
        Assert.False(picker.IsShown);
        picker.Show(_claude with { Agent = string.Empty });
        Assert.False(picker.IsShown);
    }

    [Theory]
    [InlineData("claude-code", "claude-code", "Agent: claude-code")]
    [InlineData("", "Agent", "Agent")]
    public void A_locked_place_shows_its_agent_and_says_why_it_is_off(string agent, string text, string name)
    {
        var picker = Picker(_claude with { Agent = agent, Locked = Labels.PickerStepLocked });

        Assert.Equal((true, false, text, name, "A running step can't be switched yet"), (picker.IsShown, picker.IsOpenable, picker.Text, picker.Name, picker.Tip));
    }

    [Fact]
    public async Task The_list_keeps_the_routes_order_and_says_why_an_agent_cannot_start()
    {
        var picker = Picker(_claude);

        await picker.Load(Token);

        Assert.Equal(
            [
                new PickerItem("antigravity", "Antigravity", IsEnabled: false, "not signed in", "Models: Neon Low"),
                new PickerItem("claude-code", "Claude Code", IsEnabled: true, Reason: null, "Models: Haiku, Opus"),
                new PickerItem("codex", "Codex", IsEnabled: true, Reason: null, "its model list could not be read"),
            ],
            Assert.Single(picker.Groups).Items);
        Assert.Equal(("claude-code", false), (picker.SelectedId, picker.HasStatus));
    }

    [Fact]
    public async Task A_choice_shows_at_once_and_stays_once_it_is_taken()
    {
        var picker = Picker(_claude with { Model = "opus" });
        await picker.Load(Token);

        var choice = picker.Choose("codex", Token);

        Assert.Equal(("codex", "codex"), (picker.Text, picker.SelectedId));
        Assert.All(picker.Groups.Single().Items, static i => Assert.False(i.IsEnabled));   // one switch at a time
        await picker.Choose("claude-code", Token);
        _answer.SetResult(true);
        await choice;
        picker.Show(_claude with { Agent = string.Empty, Mark = "ses_1|" });   // the new agent starts: its seat names no agent yet

        Assert.Equal((true, "codex"), (picker.IsShown, picker.Text));
        Assert.Equal("codex", Assert.Single(_chosen));
    }

    [Fact]
    public async Task A_refused_choice_puts_the_old_name_back()
    {
        var picker = Picker(_claude with { Model = "opus" });
        await picker.Load(Token);

        var choice = picker.Choose("codex", Token);
        Assert.Equal("codex", picker.Text);
        _answer.SetResult(false);
        await choice;

        Assert.Equal(("claude-code · opus", "claude-code"), (picker.Text, picker.SelectedId));
        Assert.Contains(picker.Groups.Single().Items, static i => i.IsEnabled && string.Equals(i.Id, "codex", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_taken_choice_gives_way_to_what_the_place_says_later()
    {
        var picker = Picker(_claude);
        await picker.Load(Token);
        _answer.SetResult(true);
        await picker.Choose("codex", Token);

        picker.Show(_claude);   // a read from before the switch
        Assert.Equal("codex", picker.Text);

        picker.Show(_claude with { Mark = "ses_0|failed" });   // the start failed: the old agent sits there
        Assert.Equal("claude-code", picker.Text);
    }

    [Fact]
    public async Task An_answer_for_the_card_before_leaves_the_opened_card_alone()
    {
        var picker = Picker(_claude);
        await picker.Load(Token);
        var choice = picker.Choose("codex", Token);

        picker.Show(new ModelPickerPlace("crd_2", "cursor"));
        Assert.Equal("cursor", picker.Text);
        _answer.SetResult(true);
        await choice;

        Assert.Equal("cursor", picker.Text);
    }

    [Theory]
    [InlineData("claude-code")]
    [InlineData("antigravity")]
    [InlineData("nobody")]
    public async Task The_agent_that_sits_there_and_one_that_cannot_start_are_not_sent(string agent)
    {
        var picker = Picker(_claude);
        await picker.Load(Token);

        await picker.Choose(agent, Token);

        Assert.Equal("claude-code", picker.Text);
        Assert.Empty(_chosen);
    }

    [Fact]
    public async Task A_failed_read_says_why_and_can_be_tried_again()
    {
        var picker = Picker(_claude);
        _server.ChoicesError = new Error("SND-X", ErrorKind.Conflict, "Sindri is starting.");
        await picker.Load(Token);
        Assert.Equal(("Couldn't read the agents. Sindri is starting.", true), (picker.StatusText, picker.CanTryAgain));

        _server.ChoicesError = null;
        _server.ChoicesGate = new TaskCompletionSource();
        var again = picker.Load(Token);
        Assert.Equal((Labels.PickerReading, false), (picker.StatusText, picker.CanTryAgain));
        _server.ChoicesGate.SetResult();
        await again;

        Assert.Equal((false, 3), (picker.HasStatus, picker.Groups.Single().Items.Count));
    }

    [Fact]
    public async Task A_taken_choice_clears_when_a_step_locks_or_the_place_clears()
    {
        var picker = Picker(_claude);
        await picker.Load(Token);
        _answer.SetResult(true);
        await picker.Choose("codex", Token);

        picker.Show(_claude with { Agent = string.Empty, Locked = Labels.PickerStepLocked });
        Assert.Equal(("Agent", "Agent", false), (picker.Text, picker.Name, picker.IsOpenable));

        picker.Show(place: null);
        Assert.False(picker.IsShown);
    }

    [Fact]
    public async Task A_null_agent_list_and_an_empty_error_message_stay_usable()
    {
        var picker = Picker(_claude);
        _server.Choices = new(Agents: null);
        await picker.Load(Token);
        Assert.Equal((Labels.PickerNone, false), (picker.StatusText, picker.CanTryAgain));

        _server.ChoicesError = new Error("SND-X", ErrorKind.Conflict, string.Empty);
        await picker.Load(Token);
        Assert.Equal(("Couldn't read the agents. SND-X", true), (picker.StatusText, picker.CanTryAgain));
    }
}
