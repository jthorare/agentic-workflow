using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Tests.Desktop;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Shell;
using Aw.Sindri.Ui.Views.Setup;

namespace Aw.Sindri.Ui.Tests.Setup;

/// <summary>When nothing answers, the checklist has a button that starts Sindri, not only a command to copy (#3054).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class SetupStartViewTests : FrameHost
{
    [Fact]
    public Task The_not_running_checklist_starts_sindri_from_its_button() => OnUi(async () =>
    {
        var fixture = new SetupFixture();
        var starter = new CountingSindriStarter();
        fixture.Server.GoDown();
        var setup = await fixture.Read(Token);
        setup.Starter = new SindriStartViewModel(starter, fixture.Clock);
        var window = new Window { Content = new SetupChecklist { DataContext = setup }, Width = 741, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var button = window.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(b.Name, "SetupStart", StringComparison.Ordinal));
        var shown = button.IsEffectivelyVisible;
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.Close();

        Assert.Equal((true, 1), (shown, starter.Starts));
    });

    [Fact]
    public Task A_start_that_finds_no_program_says_how_to_install_and_shows_the_command() => OnUi(async () =>
    {
        var fixture = new SetupFixture();
        fixture.Server.GoDown();
        var setup = await fixture.Read(Token);
        var start = new SindriStartViewModel(new CountingSindriStarter { Outcome = SindriStartOutcome.NotInstalled }, fixture.Clock);
        setup.Starter = start;
        var window = new Window { Content = new SetupChecklist { DataContext = setup }, Width = 741, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var before = setup.ShowsStartCommand;

        start.Start();
        Dispatcher.UIThread.RunJobs();
        var details = window.GetVisualDescendants().OfType<TextBlock>().SingleOrDefault(static b => string.Equals(b.Name, "SetupStartDetails", StringComparison.Ordinal));
        var said = details is { IsEffectivelyVisible: true } ? details.Text : null;
        window.Close();

        Assert.Equal((false, true, start.Details), (before, setup.ShowsStartCommand, said));
    });
}
