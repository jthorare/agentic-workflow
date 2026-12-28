using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Agents;
using Aw.Sindri.Ui.Views.Agents;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Frames.Tests.Views;

/// <summary>The pane header's Stop and Interrupt (#3023, #3334): present with their automation ids for a session Sindri started, the Stop id changes while it asks, and neither shows for any other session.</summary>
[Lane(TestLane.Integration)]
public sealed class TerminalHeaderControlsTests : FrameHost
{
    private static TerminalViewViewModel Attached(bool startedBySindri, FakeTimeProvider clock, ISessionControl? control = null, string name = "ideas")
    {
        var view = new TerminalViewViewModel(clock, isMac: false, control ?? new FakeSessionControl());
        view.Open(new TerminalTarget { Key = "session:claude-code/ideas", Name = name, Kind = TerminalKind.Listed, SocketKind = "sindri", StartedBySindri = startedBySindri }, TerminalOpenIntent.Look);
        view.SocketOpening();
        _ = view.Ready();
        view.FrameReceived(["a screen"], dead: false);
        return view;
    }

    [Fact]
    public Task Stop_and_Interrupt_carry_their_automation_ids_and_Stop_changes_id_while_it_asks() => OnUi(async () =>
    {
        var vm = Attached(startedBySindri: true, new FakeTimeProvider(A.Noon));
        var window = new Window { Content = new TerminalView { DataContext = vm }, Width = 1440, Height = 900 };
        window.Show();
        Settle(window);

        var stop = Named<Button>(window, "StopButton");
        var interrupt = Named<Button>(window, "InterruptButton");
        var before = (AutomationProperties.GetAutomationId(stop), stop.Content, stop.IsEffectivelyVisible, AutomationProperties.GetAutomationId(interrupt), interrupt.IsEffectivelyVisible);
        _ = await vm.PressStop(Token);
        Settle(window);
        var asking = (AutomationProperties.GetAutomationId(stop), stop.Content);

        Assert.Equal(("TerminalStop", (object?)"Stop…", true, "TerminalInterrupt", true), before);
        Assert.Equal(("TerminalStopConfirm", (object?)"Stop? Press again"), asking);
        window.Close();
    });

    [Fact]
    public Task A_session_Sindri_did_not_start_shows_neither_button() => OnUi(() =>
    {
        var vm = Attached(startedBySindri: false, new FakeTimeProvider(A.Noon));
        var window = new Window { Content = new TerminalView { DataContext = vm }, Width = 1440, Height = 900 };
        window.Show();
        Settle(window);

        Assert.False(Named<Button>(window, "StopButton").IsEffectivelyVisible);
        Assert.False(Named<Button>(window, "InterruptButton").IsEffectivelyVisible);
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task A_long_answer_to_a_stop_leaves_the_buttons_inside_the_window() => OnUi(async () =>
    {
        var control = new PaneControl(new FakeSessionStopper { Refuse = true }, static () => new Uri("http://127.0.0.1:7410/"), static _ => Task.FromResult(true));
        var vm = Attached(startedBySindri: true, new FakeTimeProvider(A.Noon), control, "Agent session");
        var window = new Window { Content = new TerminalView { DataContext = vm }, Width = 872, Height = 712 };   // the panel beside the list, in the app at 1280x800
        window.Show();
        _ = await vm.PressStop(Token);
        _ = await vm.PressStop(Token);
        Settle(window);

        Assert.NotEmpty(vm.ControlLine);
        foreach (var name in (string[])["CloseButton", "InterruptButton", "StopButton"])
        {
            var button = Named<Button>(window, name);
            var right = button.TranslatePoint(new Point(button.Bounds.Width, 0), window)!.Value.X;   // why: both are in the shown window
            Assert.True(right <= 872, name + " ends outside the window");
        }

        window.Close();
    });
}
