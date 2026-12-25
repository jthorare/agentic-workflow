using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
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
        var starter = new SetupCountingStarter();
        fixture.Server.GoDown();
        var setup = await fixture.Read(Token);
        setup.Starter = new SindriStartViewModel(starter, fixture.Clock);
        var window = new Window { Content = new SetupChecklist { DataContext = setup }, Width = 741, Height = 600 };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var button = window.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals(b.Name, "SetupStart", StringComparison.Ordinal));
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        window.Close();

        Assert.Equal(1, starter.Starts);
    });
}
