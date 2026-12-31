using Aw.Sindri.Ui.Api.Boards;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.Views.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>
/// Issue #5524 Slice 2 UI proof: Board Settings / Stage Workflows panel toggles cleanly with Card Detail Panel,
/// updates board Auto-move, binds workflows to columns, updates column header workflow badges live, pauses/resumes/removes bindings,
/// and surfaces self-trigger loop refusals inline.
/// </summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class BoardSettingsPanelTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task OnBoard(Func<Window, BoardHubViewModel, Task> body, params ComposedBoardView[] boards) =>
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(BoardSettingsPanelTests).Assembly).Dispatch(async () =>
        {
            _server.SeedBoards(boards);
            var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
            await hub.Refresh(_url, Token);
            var window = new Window { Content = new BoardView { DataContext = hub }, Width = 1440, Height = 860 };
            try
            {
                window.Show();
                Settle(window);
                await body(window, hub);
            }
            finally
            {
                window.Close();
                Dispatcher.UIThread.RunJobs();
            }

            return true;
        }, Token);

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public Task Workflows_drawer_toggles_auto_move_binds_stage_workflow_and_renders_column_header_badge_live() => OnBoard(async (window, hub) =>
    {
        var settingsPanel = window.GetVisualDescendants().OfType<Border>().Single(b => string.Equals(b.Name, "BoardSettingsRoot", StringComparison.Ordinal));
        Assert.False(settingsPanel.IsEffectivelyVisible);

        hub.SelectCard(hub.Columns[0].Cards[0]);
        await hub.OpenSettingsAsync(Token);
        Settle(window);
        Assert.Equal((false, true, true, "In Progress"), (hub.HasSelectedCard, hub.IsSettingsOpen, settingsPanel.IsEffectivelyVisible, hub.DraftColumn));
        Assert.NotEmpty(hub.AvailableWorkflowSlugs);

        await hub.SetAutoMoveAsync(enabled: true, Token);
        Settle(window);
        Assert.True(hub.BoardAutoMove);
        Assert.Contains("board-settings brd_1|on", _server.BoardCallLog, StringComparer.Ordinal);

        await BindStage(hub, window, "In Progress", "bug-to-pr", "In Review");
        var inProgressCol = hub.Columns.Single(c => string.Equals(c.Key, "In Progress", StringComparison.Ordinal));
        Assert.Equal("⚡ bug-to-pr", Assert.Single(inProgressCol.WorkflowBadges).Label);
        Assert.Contains(window.GetVisualDescendants().OfType<Border>(),
            b => b.Classes.Contains("board-wf-badge") && b.IsEffectivelyVisible && string.Equals(AutomationProperties.GetName(b), "⚡ bug-to-pr", StringComparison.Ordinal));
        Assert.Equal("Workflows (1)", hub.WorkflowsButtonText);
    }, BoardSamples.Typical);

    [Fact]
    public Task Pause_resume_remove_and_escape_update_bindings_and_column_badges() => OnBoard(async (window, hub) =>
    {
        await hub.OpenSettingsAsync(Token);
        await BindStage(hub, window, "In Progress", "bug-to-pr", "In Review");
        var inProgressCol = hub.Columns.Single(c => string.Equals(c.Key, "In Progress", StringComparison.Ordinal));

        await hub.ToggleBindingPausedAsync(hub.Bindings[0], Token);
        Settle(window);
        Assert.True(Assert.Single(hub.Bindings).Paused);
        Assert.Empty(inProgressCol.WorkflowBadges);
        Assert.Equal("Workflows", hub.WorkflowsButtonText);

        await hub.ToggleBindingPausedAsync(hub.Bindings[0], Token);
        Settle(window);
        _ = Assert.Single(inProgressCol.WorkflowBadges);

        await hub.RemoveBindingAsync(hub.Bindings[0], Token);
        Settle(window);
        Assert.Empty(hub.Bindings);
        Assert.Empty(inProgressCol.WorkflowBadges);

        Assert.True(hub.HandleEscape());
        Settle(window);
        Assert.False(hub.IsSettingsOpen);
    }, BoardSamples.Typical);

    [Fact]
    public Task Self_trigger_loop_refusal_surfaces_inline_in_settings_drawer() => OnBoard(async (window, hub) =>
    {
        await hub.OpenSettingsAsync(Token);
        await BindStage(hub, window, "In Progress", "bug-to-pr", "In Progress");

        Assert.True(hub.HasSettingsError);
        Assert.Contains("SND-BOARD-008", hub.SettingsError, StringComparison.Ordinal);
        Assert.Empty(hub.Bindings);
        var err = window.GetVisualDescendants().OfType<TextBlock>().Single(t => string.Equals(t.Name, "SettingsErrorText", StringComparison.Ordinal));
        Assert.True(err.IsEffectivelyVisible);
    }, BoardSamples.Typical);

    [Fact]
    public Task A_circle_of_saved_bindings_is_named_on_the_board_and_in_the_drawer_while_auto_move_is_on() => OnBoard(async (window, hub) =>
    {
        const string circle = "In Review -> In Progress -> In Review: bug-to-pr (on exit of In Progress) and bug-to-pr (on enter of In Progress) send a card round.";
        _server.BoardBindingCircles = [circle];
        await hub.OpenSettingsAsync(Token);
        Settle(window);
        var chip = window.GetVisualDescendants().OfType<Border>().Single(b => string.Equals(b.Name, "BoardCirclesPill", StringComparison.Ordinal));
        var note = window.GetVisualDescendants().OfType<TextBlock>().Single(t => string.Equals(t.Name, "SettingsCirclesText", StringComparison.Ordinal));
        Assert.False(chip.IsEffectivelyVisible || note.IsEffectivelyVisible);

        await hub.SetAutoMoveAsync(enabled: true, Token);
        Settle(window);

        Assert.True(chip.IsEffectivelyVisible && note.IsEffectivelyVisible);
        Assert.Equal(circle, note.Text);
        Assert.Equal(circle, AutomationProperties.GetName(chip));
    }, BoardSamples.Typical);

    [Fact]
    public Task Clicking_a_card_closes_settings_panel_and_opens_card_detail() => OnBoard(async (window, hub) =>
    {
        await hub.OpenSettingsAsync(Token);
        Settle(window);
        Assert.True(hub.IsSettingsOpen);

        hub.SelectCard(hub.Columns[0].Cards[0]);
        Settle(window);

        Assert.False(hub.IsSettingsOpen);
        Assert.True(hub.HasSelectedCard);
    }, BoardSamples.Typical);

    [Fact]
    public Task The_close_button_of_a_long_settings_panel_takes_a_real_click() => OnBoard(async (window, hub) =>
    {
        window.Height = 560;
        await hub.OpenSettingsAsync(Token);
        Settle(window);
        var close = window.GetVisualDescendants().OfType<Button>().Single(b => string.Equals(b.Name, "SettingsCloseButton", StringComparison.Ordinal));
        var middle = close.TranslatePoint(new Point(close.Bounds.Width / 2, close.Bounds.Height / 2), window)!.Value;

        window.MouseMove(middle);
        Settle(window);
        window.MouseDown(middle, MouseButton.Left);
        window.MouseUp(middle, MouseButton.Left);
        Settle(window);

        Assert.False(hub.IsSettingsOpen);
    }, BoardSamples.Typical);

    [Fact]
    public Task Escape_closes_the_settings_panel_when_nothing_on_the_board_had_the_focus() => OnBoard(async (window, hub) =>
    {
        await hub.OpenSettingsAsync(Token);
        Settle(window);

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Settle(window);

        Assert.False(hub.IsSettingsOpen);
    }, BoardSamples.Typical);

    [Fact]
    public Task Escape_in_an_open_list_of_the_panel_closes_the_list_and_not_the_panel() => OnBoard(async (window, hub) =>
    {
        await hub.OpenSettingsAsync(Token);
        Settle(window);
        var list = window.GetVisualDescendants().OfType<ComboBox>().Single(c => string.Equals(c.Name, "SettingsColumnPicker", StringComparison.Ordinal));
        _ = list.Focus();
        list.IsDropDownOpen = true;
        Settle(window);

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Settle(window);

        Assert.Equal((false, true), (list.IsDropDownOpen, hub.IsSettingsOpen));
    }, BoardSamples.Typical);

    [Theory]
    [InlineData(PhysicalKey.Escape)]
    [InlineData(PhysicalKey.Enter)]
    public Task Closing_the_panel_by_keyboard_gives_the_focus_back_to_Settings(PhysicalKey close) => OnBoard(async (window, _) =>
    {
        var settings = OpenByKeyboard(window);

        window.KeyPressQwerty(close, RawInputModifiers.None);   // Enter presses the close button, which has the focus
        Settle(window);

        Assert.Same(settings, window.FocusManager?.GetFocusedElement());
        await Task.CompletedTask;
    }, BoardSamples.Typical);

    [Fact]
    public Task Shift_Tab_from_the_close_button_lands_on_a_control_that_shows_the_focus() => OnBoard(async (window, _) =>
    {
        var settings = OpenByKeyboard(window);
        Assert.NotNull(settings);

        window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.Shift);
        Settle(window);

        var held = Assert.IsType<Control>(window.FocusManager?.GetFocusedElement(), exactMatch: false);
        Assert.NotEqual("BoardSettingsRoot", held.Name, StringComparer.Ordinal);
        Assert.Contains(":focus-visible", held.Classes, StringComparer.Ordinal);
        await Task.CompletedTask;
    }, BoardSamples.Typical);

    [Fact]
    public Task A_clicked_card_opens_over_the_settings_and_Escape_then_closes_it() => OnBoard(async (window, hub) =>
    {
        _ = OpenByKeyboard(window);
        var face = window.GetVisualDescendants().OfType<Border>().First(b => b.IsEffectivelyVisible && b.DataContext is BoardCardViewModel && b.Classes.Contains("board-card"));
        var at = face.TranslatePoint(new Point(20, 14), window)!.Value;   // the title

        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Settle(window);
        Assert.Equal((false, true), (hub.IsSettingsOpen, hub.HasSelectedCard));

        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Settle(window);
        Assert.False(hub.HasSelectedCard, "focus: " + window.FocusManager?.GetFocusedElement());
        await Task.CompletedTask;
    }, BoardSamples.Typical);

    [Fact]
    public Task With_workflows_to_pick_the_form_has_the_list_and_no_box() => OnBoard(async (window, hub) =>
    {
        await hub.OpenSettingsAsync(Token);
        Settle(window);

        var picker = window.GetVisualDescendants().OfType<ComboBox>().Single(b => string.Equals(b.Name, "SettingsWorkflowPicker", StringComparison.Ordinal));
        var box = window.GetVisualDescendants().OfType<TextBox>().Single(b => string.Equals(b.Name, "SettingsWorkflowBox", StringComparison.Ordinal));
        Assert.True(picker.IsEffectivelyVisible);
        Assert.False(box.IsEffectivelyVisible);
    }, BoardSamples.Typical);

    [Fact]
    public Task With_no_workflow_to_pick_the_form_has_the_box()
    {
        _server.WorkflowsAnswer = new RouteAnswer(System.Net.HttpStatusCode.OK, """{"workflows":[]}""");
        return OnBoard(async (window, hub) =>
        {
            await hub.OpenSettingsAsync(Token);
            Settle(window);

            var picker = window.GetVisualDescendants().OfType<ComboBox>().Single(b => string.Equals(b.Name, "SettingsWorkflowPicker", StringComparison.Ordinal));
            var box = window.GetVisualDescendants().OfType<TextBox>().Single(b => string.Equals(b.Name, "SettingsWorkflowBox", StringComparison.Ordinal));
            Assert.False(picker.IsEffectivelyVisible);
            Assert.True(box.IsEffectivelyVisible);
        }, BoardSamples.Typical);
    }

    private static Button OpenByKeyboard(Window window)
    {
        var settings = window.GetVisualDescendants().OfType<Button>().Single(b => string.Equals(b.Name, "BoardSettingsButton", StringComparison.Ordinal));
        _ = settings.Focus(NavigationMethod.Tab);
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Settle(window);
        return settings;
    }

    private static async Task BindStage(BoardHubViewModel hub, Window window, string column, string workflow, string outcome)
    {
        hub.DraftColumn = column;
        hub.DraftTrigger = Labels.BoardTriggerEnter;
        hub.DraftWorkflowSlug = workflow;
        hub.DraftOutcomeColumn = outcome;
        await hub.SaveBindingAsync(Token);
        Settle(window);
    }
}
