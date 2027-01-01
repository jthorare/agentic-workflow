using System.Net;
using System.Text.Json.Nodes;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Workflows;
using Aw.Sindri.Ui.Views.Controls;
using Aw.Sindri.Ui.Views.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Tests.Workflows;

/// <summary>The Workflows step editor wires <see cref="ModelPickerButton"/> on run_agent steps so a person can pick agent and model visually (issue 5696 L25).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class WorkflowStepModelPickerTests
{
    private readonly WorkflowsFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task A_run_agent_step_shows_the_picker_and_non_agent_steps_hide_it() => OnSheet(async (window, page, sheet) =>
    {
        var button = PickerOf(sheet);
        Assert.Equal((true, true, "The order decides"), (button.IsEffectivelyVisible, button.IsEffectivelyEnabled, Shown(button)));

        page.CloseSettings();
        Assert.True(page.Runs.Graph!.SelectNode("start"));
        await page.OpenSettings(Token);
        Settle(window);

        Assert.False(button.IsEffectivelyVisible);
    });

    [Fact]
    public Task Picking_agent_and_model_updates_fields_and_saves_both_in_one_ops_call() => OnSheet(async (window, page, sheet) =>
    {
        await Open(window, sheet);

        Row(sheet, "Opus").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Settle(window);

        Assert.Equal("claude-code · opus", Shown(PickerOf(sheet)));
        Assert.Equal("claude-code", Field(page, "agent").Text);
        Assert.Equal("opus", Field(page, "model").Text);

        await page.Save(Token);

        var sent = Assert.Single(_f.Server.AppliedWorkflowOps);
        Assert.Equal((Slug, 2), (sent.Slug, sent.BaseRevision));
        Assert.True(JsonNode.DeepEquals(
            JsonNode.Parse("""[{"op":"set_config","node":"agent","path":"agent","value":"claude-code"},{"op":"set_config","node":"agent","path":"model","value":"opus"}]"""),
            JsonNode.Parse(sent.Ops)), sent.Ops);
    });

    [Fact]
    public Task Picking_agent_default_and_order_decides_clears_model_and_agent() => OnSheet(async (window, page, sheet) =>
    {
        Assert.Equal("claude-code · opus", Shown(PickerOf(sheet)));

        await Open(window, sheet);
        Row(sheet, "Claude Code (default)").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Assert.Equal(("claude-code", "claude-code", string.Empty), (Shown(PickerOf(sheet)), Field(page, "agent").Text, Field(page, "model").Text));

        await Open(window, sheet);
        Row(sheet, "The order decides").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Assert.Equal(("The order decides", string.Empty, string.Empty), (Shown(PickerOf(sheet)), Field(page, "agent").Text, Field(page, "model").Text));

        await page.Save(Token);

        var sent = Assert.Single(_f.Server.AppliedWorkflowOps);
        Assert.True(JsonNode.DeepEquals(
            JsonNode.Parse("""[{"op":"set_config","node":"agent","path":"agent","value":null},{"op":"set_config","node":"agent","path":"model","value":null}]"""),
            JsonNode.Parse(sent.Ops)), sent.Ops);
    }, agent: "claude-code", model: "opus");

    [Fact]
    public Task A_new_run_agent_step_picks_agent_and_model_into_add_node() => OnSheet(async (window, page, sheet) =>
    {
        page.CloseSettings();
        await page.GraphEdit.BeginAdd(Token);
        var block = page.GraphEdit.Groups.SelectMany(static g => g.Blocks).Single(static b => string.Equals(b.Type, "run_agent", StringComparison.Ordinal));
        await page.GraphEdit.AddStep(block, Token);
        Settle(window);
        Assert.Equal((true, "The order decides"), (PickerOf(sheet).IsEffectivelyVisible, Shown(PickerOf(sheet))));

        await Open(window, sheet);
        Row(sheet, "Haiku").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Settle(window);
        Field(page, "repo").Text = "web";
        Field(page, "prompt").Text = "Check drift";
        await page.Save(Token);

        var sent = Assert.Single(_f.Server.AppliedWorkflowOps);
        var ops = JsonNode.Parse(sent.Ops)!.AsArray();
        var config = ops[0]!["config"]!.AsObject();
        Assert.Equal("claude-code", config["agent"]?.GetValue<string>());
        Assert.Equal("haiku", config["model"]?.GetValue<string>());
    });

    [Fact]
    public Task Direct_field_edits_sync_the_picker_and_unavailable_agents_stay_disabled() => OnSheet(async (window, page, sheet) =>
    {
        Field(page, "agent").Text = "codex";
        Field(page, "model").Text = "gpt-5";
        Settle(window);
        Assert.Equal("codex · gpt-5", Shown(PickerOf(sheet)));

        await Open(window, sheet);
        var row = Row(sheet, "Antigravity");
        Assert.True(row.IsUnavailable);
        Assert.StartsWith("not signed in", AutomationProperties.GetHelpText(row), StringComparison.Ordinal);
        Assert.True(row.Focus(NavigationMethod.Tab));
        Key(window, PhysicalKey.Enter);

        Assert.Equal(("codex", "gpt-5", "codex · gpt-5"), (Field(page, "agent").Text, Field(page, "model").Text, Shown(PickerOf(sheet))));
    });

    [Fact]
    public Task Keyboard_navigates_the_step_picker_and_escape_keeps_the_sheet_open() => OnSheet(async (window, page, sheet) =>
    {
        var button = PickerOf(sheet);
        Assert.True(button.Focus(NavigationMethod.Tab));
        Key(window, PhysicalKey.Enter);
        await Until(window, () => HasKeys(sheet, "The order decides"));
        Assert.Equal("Agent and model", AutomationProperties.GetName(InList<ListPicker>(sheet).Single()));

        Key(window, PhysicalKey.Escape);
        await Until(window, () => button.IsFocused);
        Assert.Equal((false, true), (button.Flyout!.IsOpen, page.IsSettingsOpen));

        Key(window, PhysicalKey.Enter);
        await Until(window, () => HasKeys(sheet, "The order decides"));
        Key(window, PhysicalKey.ArrowDown);   // Antigravity (disabled, focusable)
        Key(window, PhysicalKey.ArrowDown);   // Claude Code (default)
        Key(window, PhysicalKey.ArrowDown);   // Haiku
        Assert.True(HasKeys(sheet, "Haiku"));
        Key(window, PhysicalKey.Enter);
        await Until(window, () => button.IsFocused);

        Assert.Equal((false, "claude-code · haiku", "claude-code", "haiku"), (button.Flyout!.IsOpen, Shown(button), Field(page, "agent").Text, Field(page, "model").Text));
    });

    [Fact]
    public Task Stale_reload_locks_the_picker_and_closes_an_open_flyout() => OnSheet(async (window, page, sheet) =>
    {
        var button = PickerOf(sheet);
        await Open(window, sheet);
        Assert.True(button.Flyout!.IsOpen);

        page.Editor.MarkChangedElsewhere();
        Settle(window);

        Assert.Equal((false, false), (button.Flyout!.IsOpen, button.IsEffectivelyEnabled));
        Assert.Equal(page.Editor.ReloadPromptText, ToolTip.GetTip(button));
    });

    private static ConfigFieldViewModel Field(WorkflowsPageViewModel page, string name) =>
        page.Editor.Fields.Single(f => string.Equals(f.Name, name, StringComparison.Ordinal));

    private static Button PickerOf(Control sheet) => Named<Button>(sheet, "PickerButton");

    private static string? Shown(Button button) => Named<TextBlock>(button, "PickerText").Text;

    private static IEnumerable<T> InList<T>(Control sheet)
        where T : Control => ((Control)((Flyout)PickerOf(sheet).Flyout!).Content!).GetVisualDescendants().OfType<T>();

    private static SelectableTile Row(Control sheet, string name) =>
        InList<SelectableTile>(sheet).Single(t => string.Equals(AutomationProperties.GetName(t), name, StringComparison.Ordinal));

    private static bool HasKeys(Control sheet, string name) =>
        InList<SelectableTile>(sheet).Any(t => t.IsFocused && string.Equals(AutomationProperties.GetName(t), name, StringComparison.Ordinal));

    private static T Named<T>(Control root, string name)
        where T : Control => root.GetVisualDescendants().OfType<T>().Single(c => string.Equals(c.Name, name, StringComparison.Ordinal));

    private static async Task Open(Window window, Control sheet)
    {
        var flyout = (Flyout)PickerOf(sheet).Flyout!;
        flyout.ShowAt(PickerOf(sheet));
        await Until(window, () =>
        {
            TopLevel.GetTopLevel((Control)flyout.Content!)?.UpdateLayout();
            return InList<SelectableTile>(sheet).ToList() is { Count: > 0 } tiles
                && tiles.TrueForAll(static t => t.GetVisualDescendants().OfType<TextBlock>().Any(static b => b.Text is { Length: > 0 }));
        });
    }

    private static void Key(Window window, PhysicalKey key)
    {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        window.KeyReleaseQwerty(key, RawInputModifiers.None);
        Settle(window);
    }

    private static async Task Until(Window window, Func<bool> done)
    {
        for (var tries = 0; tries < 100 && !done(); tries++)
        {
            await Task.Delay(20, Token);
            Settle(window);
        }

        Assert.True(done());
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    private void SeedAgentConfig(string? agent, string? model)
    {
        if (agent is null && model is null)
        {
            return;
        }

        var found = Golden("workflows-slug", "found");
        var node = found["spec"]!["nodes"]!.AsArray().Single(static n => string.Equals(n!["id"]?.GetValue<string>(), "agent", StringComparison.Ordinal))!;
        var config = node["config"]!.AsObject();
        if (agent is not null)
        {
            config["agent"] = agent;
        }

        if (model is not null)
        {
            config["model"] = model;
        }

        _f.Server.WorkflowAnswers[Slug] = new RouteAnswer(HttpStatusCode.OK, found.ToJsonString());
    }

    private async Task OnSheet(Func<Window, WorkflowsPageViewModel, WorkflowEditorSheet, Task> body, string? agent = null, string? model = null) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(WorkflowStepModelPickerTests).Assembly).Dispatch(async () =>
        {
            _f.Server.WorkflowBlocksAnswer = RouteAnswer.Api("workflows-blocks", "listed");
            SeedAgentConfig(agent, model);
            var page = await _f.Shown(Token);
            await page.OpenWorkflow(Slug, Token);
            Assert.True(page.Runs.Graph!.SelectNode("agent"));
            await page.OpenSettings(Token);
            var sheet = new WorkflowEditorSheet { DataContext = page };
            var window = new Window { Content = new ScrollViewer { Content = sheet }, Width = 640, Height = 800 };
            try
            {
                window.Show();
                Settle(window);
                await body(window, page, sheet);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);
}
