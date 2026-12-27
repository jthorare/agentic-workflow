using System.Net;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Settings;
using Aw.Sindri.Ui.Views;

namespace Aw.Sindri.Ui.Tests.Setup;

/// <summary>The checklist names no setup command: the flag it named does nothing any more (#3115).</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class SetupRunLineViewTests : FrameHost
{
    [Fact]
    public Task The_checklist_shows_no_setup_command() => OnUi(async () =>
    {
        Server.SetupAnswer = new RouteAnswer(HttpStatusCode.OK, SetupFixture.Golden("failed").ToJsonString());
        var (window, shell) = await Connected(s => s.Setup.Steps.Count > 0, 741, 900);
        window.SettingsSlot.Content = new SettingsView { DataContext = new SettingsViewModel(new Preferences(new InMemoryPreferencesStore()), Motion, _ => { }, shell.Setup) };
        shell.GoTo(PageId.Settings);
        Settle(window);

        Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBlock>(), static t => t.Text?.Contains("setup.sh", StringComparison.Ordinal) == true);
    });
}
