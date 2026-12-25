using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.Views.Agents;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Tests.Agents.Page;

/// <summary>With the live pane open the list is 360 px wide: its names must still say which session is which (#6566).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class AgentsPaneNameWidthTests : FrameHost
{
    private const string ReadyJson = "{\"t\":\"ready\",\"v\":1,\"host\":{\"socket\":\"s\",\"session\":\"x\",\"pane\":\"%3\"}}";
    private const string WithPane = "aaaaaaaa-0000-4000-8000-000000000001";
    private const double ReadableNameWidth = 150;

    [Fact]
    public Task The_name_column_stays_readable_while_the_pane_is_open() => OnUi(async () =>
    {
        Terminal = new FakeTerminalConnector
        {
            Script = [ReadyJson, FakeTerminalConnector.FixtureOut().First(m => TerminalSocketMessages.Parse(m).Kind == TerminalServerKind.Frame)],
            StaysOpen = true,
        };
        var (window, shell) = await Connected(width: 1280);
        shell.GoTo(PageId.Agents);
        await Until(window, () => shell.Agents.Drawn > 0, "the Agents page never read the list");
        for (var i = 0; i < 6 && shell.Agents.SelectedKey?.Contains(WithPane, StringComparison.Ordinal) != true; i++)
        {
            window.KeyPress(Key.J, RawInputModifiers.None, PhysicalKey.J, keySymbol: "j");
            Dispatcher.UIThread.RunJobs();
        }

        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, keySymbol: null);
        Dispatcher.UIThread.RunJobs();
        await Until(window, () => shell.Agents.IsTerminalOpen, "the pane never opened");
        Settle(window);

        var rows = window.GetVisualDescendants().OfType<SessionRow>().Where(r => r.IsEffectivelyVisible).ToList();
        Assert.NotEmpty(rows);
        Assert.All(rows, row => Assert.True(Named<Grid>(row, "SessionRowGrid").ColumnDefinitions[1].ActualWidth >= ReadableNameWidth,
            string.Create(CultureInfo.InvariantCulture, $"the name column is {Named<Grid>(row, "SessionRowGrid").ColumnDefinitions[1].ActualWidth} px")));
    });
}
