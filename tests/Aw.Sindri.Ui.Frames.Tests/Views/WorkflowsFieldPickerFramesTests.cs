using System.Net;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Workflows;
using static Aw.Sindri.Ui.Tests.Workflows.WorkflowsFixture;

namespace Aw.Sindri.Ui.Frames.Tests.Views;

/// <summary>#3033: in a step's text field "/" opens the picker of upstream outputs; Up, Down and Enter (or a click) pick one into the text; Esc closes only the picker and the sheet stays open.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class WorkflowsFieldPickerFramesTests : FrameHost
{
    private const string NewestRun = "morning-check@1:3";

    // The "found" workflow's agent step with its prompt emptied (a "/" opens the picker only in an empty field), its sheet open, and the newest run served with the trigger's payload.
    private Task<(Window Window, TextBox Box, ConfigFieldViewModel Field)> OnEmptyPrompt() => OnPrompt(text: string.Empty, inLoop: false);

    // The same, with the prompt set to <text> (caret at its end) and, when inLoop, the agent step sitting between a for_each and its collect (#4774).
    private async Task<(Window Window, TextBox Box, ConfigFieldViewModel Field)> OnPrompt(string text, bool inLoop)
    {
        Server.WorkflowBlocksAnswer = RouteAnswer.Api("workflows-blocks", "listed");
        if (inLoop)
        {
            var found = Golden("workflows-slug", "found");
            var spec = found["spec"]!;
            spec["nodes"] = JsonNode.Parse("""[{"id":"start","type":"manual","config":{}},{"id":"each","type":"for_each","config":{"items":"{{trigger.payload}}"}},{"id":"agent","type":"run_agent","title":"Check the repos","config":{"prompt":"x"}},{"id":"gather","type":"collect","config":{}}]""");
            spec["edges"] = JsonNode.Parse("""[{"from":"start","to":"each"},{"from":"each","to":"agent"},{"from":"agent","to":"gather"}]""");
            Server.WorkflowAnswers[Slug] = new RouteAnswer(HttpStatusCode.OK, found.ToJsonString());
        }
        else
        {
            Server.WorkflowAnswers[Slug] = RouteAnswer.Api("workflows-slug", "found");
        }

        Server.WorkflowRunsAnswers[Slug] = RouteAnswer.Api("workflows-slug-runs", "list-three");
        var run = Golden("workflow-runs-run", "finished");
        run["id"] = NewestRun;
        run["nodes"]!.AsArray()[0]!["output"] = JsonNode.Parse("""{"payload":{"pr":7}}""");
        Server.WorkflowRunAnswers[NewestRun] = new RouteAnswer(HttpStatusCode.OK, run.ToJsonString());
        var (window, shell) = await Connected(width: 1280, height: 1000);
        shell.GoTo(PageId.Workflows);
        await Until(window, () => shell.Workflows.Rows.Count > 0, "the Workflows page never read the list");
        await shell.Workflows.OpenWorkflow(Slug, CancellationToken.None);
        await Until(window, () => shell.Workflows.Runs.Graph is not null, "the graph never showed");
        Assert.True(shell.Workflows.Runs.Graph!.SelectNode("agent"));
        await shell.Workflows.OpenSettings(CancellationToken.None);
        await Until(window, () => shell.Workflows.Editor.Fields.Count > 0 && Visible(window, "EditorFields"), "the editor never showed the agent step's fields");
        var field = shell.Workflows.Editor.Fields.Single(static f => string.Equals(f.Name, "prompt", StringComparison.Ordinal));
        field.Text = text;
        Settle(window);
        var box = window.GetVisualDescendants().OfType<TextBox>().Single(t => t.IsEffectivelyVisible && ReferenceEquals(t.DataContext, field));
        Assert.True(box.Focus(NavigationMethod.Tab));
        box.CaretIndex = text.Length;
        return (window, box, field);
    }

    private static Control Picker(TextBox box) => box.GetVisualParent()!.GetVisualDescendants().OfType<Control>().Single(static c => string.Equals(c.Name, "EditorFieldPicker", StringComparison.Ordinal));

    private static void Press(Window window, Key key, PhysicalKey physical)
    {
        window.KeyPress(key, RawInputModifiers.None, physical, keySymbol: null);
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public Task A_slash_in_an_empty_field_opens_the_picker_and_Enter_puts_the_reference_in_the_text() => OnUi(async () =>
    {
        var (window, box, field) = await OnEmptyPrompt();

        window.KeyTextInput("/");
        await Until(window, () => Picker(box).IsEffectivelyVisible, "typing / never opened the picker");

        var rows = Picker(box).GetVisualDescendants().OfType<Control>().Where(static c => string.Equals(c.Name, "EditorFieldPickerRow", StringComparison.Ordinal)).ToList();
        _ = Assert.Single(rows);   // the trigger's payload: the agent step reads only what runs before it
        Assert.Contains(Picker(box).GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && string.Equals(t.Text, """= {"pr":7}""", StringComparison.Ordinal));   // the newest run's value fills in

        Press(window, Key.Enter, PhysicalKey.Enter);
        await Until(window, () => string.Equals(field.Text, "{{trigger.payload}}", StringComparison.Ordinal), "Enter never wrote the reference");

        Assert.False(Picker(box).IsEffectivelyVisible);
        Assert.Equal("{{trigger.payload}}", box.Text);
    });

    [Fact]
    public Task Escape_closes_only_the_picker_and_the_sheet_stays_open() => OnUi(async () =>
    {
        var (window, box, field) = await OnEmptyPrompt();
        window.KeyTextInput("/");
        await Until(window, () => Picker(box).IsEffectivelyVisible, "typing / never opened the picker");

        Press(window, Key.Escape, PhysicalKey.Escape);
        await Until(window, () => !Picker(box).IsEffectivelyVisible, "Escape never closed the picker");

        Assert.True(Visible(window, "EditorFields"), "Escape closed the sheet as well");
        Assert.Equal("/", field.Text);   // the typed slash stays
    });

    [Fact]
    public Task A_slash_after_a_word_and_a_space_opens_the_picker() => OnUi(async () =>
    {
        var (window, box, field) = await OnPrompt("Hi ", inLoop: false);

        window.KeyTextInput("/");
        await Until(window, () => Picker(box).IsEffectivelyVisible, "typing / after 'Hi ' never opened the picker");

        Assert.Equal("Hi /", field.Text);
        Frame(window, "slash-after-text-1280", "workflows-picker-");
    });

    [Fact]
    public Task In_a_for_each_body_the_picker_also_offers_the_loop_and_workflow_rows() => OnUi(async () =>
    {
        var (window, box, _) = await OnPrompt(string.Empty, inLoop: true);

        window.KeyTextInput("/");
        await Until(window, () => Picker(box).IsEffectivelyVisible, "typing / never opened the picker");

        var texts = Picker(box).GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible).Select(static t => t.Text ?? string.Empty).ToList();
        Assert.Contains("This loop", texts, StringComparer.Ordinal);
        Assert.Contains("This workflow", texts, StringComparer.Ordinal);
        Assert.Contains("item", texts, StringComparer.Ordinal);
        Assert.Contains("itemIndex", texts, StringComparer.Ordinal);
        Frame(window, "in-loop-1280", "workflows-picker-");
    });
}
