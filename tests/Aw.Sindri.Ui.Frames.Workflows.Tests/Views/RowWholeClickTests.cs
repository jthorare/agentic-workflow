using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Connections;
using Aw.Sindri.Ui.Views.Queue;

namespace Aw.Sindri.Ui.Frames.Workflows.Tests.Views;

/// <summary>Queue and Connections rows open from anywhere on the row outside their own buttons (#2592).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class RowWholeClickTests : FrameHost
{
    private static Point Centre(Control control, Window window) =>
        control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)
            ?? throw new InvalidOperationException($"{control.Name ?? control.GetType().Name} is not in the window");

    private static void Click(Window window, Control control, MouseButton button = MouseButton.Left)
    {
        var at = Centre(control, window);
        window.MouseMove(at, RawInputModifiers.None);
        window.MouseDown(at, button, RawInputModifiers.None);
        window.MouseUp(at, button, RawInputModifiers.None);
        Settle(window);
    }

    private async Task<(Window Window, ShellViewModel Shell, ItemRow Row)> OnQueue(string? scenario = null)
    {
        if (scenario is not null)
        {
            Server.QueueView = RouteAnswer.UiScenarios("queue", scenario);
        }

        var (window, shell) = await Connected(width: 1280, height: 900);
        shell.GoTo(PageId.Work);
        await Until(window, () => window.GetVisualDescendants().OfType<ItemRow>().Any(r => r.IsEffectivelyVisible), "the Queue page never drew a row");
        var row = window.GetVisualDescendants().OfType<ItemRow>().First(r => r.IsEffectivelyVisible);
        return (window, shell, row);
    }

    private async Task<(Window Window, ShellViewModel Shell, ConnectionRow Row)> OnConnections()
    {
        _ = Server.SeedConnection(FakeSindriApi.ConnectionRow("acme:key", "error", "rest", "the provider refused the refresh"));
        var (window, shell) = await Connected(width: 1280, height: 900);
        shell.GoTo(PageId.Connections);
        await Until(window, () => shell.Connections.Drawn > 0 && window.GetVisualDescendants().OfType<ConnectionRow>().Any(r => r.IsEffectivelyVisible), "the Connections page never drew a row");
        var row = window.GetVisualDescendants().OfType<ConnectionRow>().First(r => r.IsEffectivelyVisible);
        return (window, shell, row);
    }

    [Fact]
    public Task Clicking_a_Queue_rows_other_column_opens_its_sheet() => OnUi(async () =>
    {
        var (window, shell, row) = await OnQueue();

        Click(window, Named<TextBlock>(row, "StateText"));

        await Until(window, () => shell.IsSheetOpen && string.Equals(shell.Item.ItemId, row.ItemId, StringComparison.Ordinal), "clicking the Queue row never opened its sheet");
    });

    [Fact]
    public Task Clicking_a_Queue_rows_action_button_does_not_open_its_sheet() => OnUi(async () =>
    {
        var (window, shell, row) = await OnQueue("extra-p4-waiting");
        var copy = Named<Control>(row, "PrimaryAction").GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible);

        Click(window, copy);

        Assert.False(shell.IsSheetOpen);
    });

    [Fact]
    public Task Clicking_a_Queue_rows_action_area_text_does_not_open_its_sheet() => OnUi(async () =>
    {
        var (window, shell, row) = await OnQueue("extra-p4-waiting");

        Click(window, Named<TextBlock>(row, "CliText"));

        Assert.False(shell.IsSheetOpen);
    });

    [Fact]
    public Task Dragging_off_a_Queue_row_before_releasing_does_not_open_its_sheet() => OnUi(async () =>
    {
        var (window, shell, row) = await OnQueue();
        DragOff(window, Named<TextBlock>(row, "StateText"));

        Assert.False(shell.IsSheetOpen);
    });

    [Fact]
    public Task Right_clicking_a_Queue_row_does_not_open_its_sheet() => OnUi(async () =>
    {
        var (window, shell, row) = await OnQueue();

        Click(window, Named<TextBlock>(row, "StateText"), MouseButton.Right);

        Assert.False(shell.IsSheetOpen);
    });

    [Fact]
    public Task Clicking_a_Connections_rows_other_column_opens_its_sheet() => OnUi(async () =>
    {
        var (window, shell, row) = await OnConnections();

        Click(window, Named<Border>(row, "ConnectionRowChip"));

        await Until(window, () => shell.IsConnectionSheet && shell.ConnectionSheet.Phase == FramePhase.Shown, "clicking the Connections row never opened its sheet");
    });

    [Fact]
    public Task Clicking_a_Connections_rows_action_button_does_not_open_its_sheet() => OnUi(async () =>
    {
        var (window, shell, row) = await OnConnections();

        Click(window, Named<Button>(row, "ConnRemove"));

        Assert.True(Visible(row, "ConnConfirm"));
        Assert.False(shell.IsConnectionSheet);
        Assert.False(shell.IsSheetOpen);
    });

    [Fact]
    public Task Clicking_a_Connections_rows_confirm_prompt_does_not_open_its_sheet() => OnUi(async () =>
    {
        var (window, shell, row) = await OnConnections();
        Click(window, Named<Button>(row, "ConnRemove"));
        Assert.True(Visible(row, "ConnConfirmAsk"));

        Click(window, Named<Border>(row, "ConnConfirmAsk"));

        Assert.False(shell.IsConnectionSheet);
        Assert.False(shell.IsSheetOpen);
    });

    [Fact]
    public Task Clicking_a_Connections_rows_disabled_action_button_does_not_open_its_sheet() => OnUi(async () =>
    {
        var (window, shell, row) = await OnConnections();
        var test = Named<Button>(row, "ConnTest");
        test.IsEnabled = false;
        Settle(window);

        Click(window, test);

        Assert.False(shell.IsConnectionSheet);
        Assert.False(shell.IsSheetOpen);
    });

    [Fact]
    public Task Dragging_off_a_Connections_row_before_releasing_does_not_open_its_sheet() => OnUi(async () =>
    {
        var (window, shell, row) = await OnConnections();
        DragOff(window, Named<Border>(row, "ConnectionRowChip"));

        Assert.False(shell.IsConnectionSheet);
        Assert.False(shell.IsSheetOpen);
    });

    [Fact]
    public Task Right_clicking_a_Connections_row_does_not_open_its_sheet() => OnUi(async () =>
    {
        var (window, shell, row) = await OnConnections();

        Click(window, Named<Border>(row, "ConnectionRowChip"), MouseButton.Right);

        Assert.False(shell.IsConnectionSheet);
        Assert.False(shell.IsSheetOpen);
    });

    private static void DragOff(Window window, Control control)
    {
        var at = Centre(control, window);
        var away = new Point(1, 1);
        window.MouseMove(at, RawInputModifiers.None);
        window.MouseDown(at, MouseButton.Left, RawInputModifiers.None);
        window.MouseMove(away, RawInputModifiers.LeftMouseButton);
        window.MouseUp(away, MouseButton.Left, RawInputModifiers.None);
        Settle(window);
    }
}
