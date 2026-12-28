using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Shell;

/// <summary>The shell reads the standing instructions when Settings opens and says so on the page when Sindri stops.</summary>
[Lane(TestLane.Unit)]
public sealed class ShellStandingInstructionsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private readonly FakeSindriApi _server = new()
    {
        Catalog = RouteAnswer.Api("commands", "catalog"),
        QueueView = RouteAnswer.SpecShaped("queue", "extra-p4-waiting"),
        NeedsYouView = RouteAnswer.Api("needs-you", "empty"),
        StandingAll = "Write plain English.",
    };

    private async Task<ShellViewModel> OnSettings()
    {
        var records = new InMemoryEndpointRecords();
        records.Write(A.Record());
        var shell = new ShellViewModel(records, _server, new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard());
        await shell.Restore(Token);
        var run = shell.Run(Token);
        await ShellWait.Until(shell, run, () => shell.Health.ViewReads > 0, Token);

        shell.GoTo(PageId.Settings);
        await ShellWait.Until(shell, run, () => !shell.StandingInstructions.General.IsReadOnly, Token);
        return shell;
    }

    [Fact]
    public Task Opening_Settings_reads_the_standing_instructions() => UiThread.Run(async () =>
    {
        var shell = await OnSettings();

        Assert.Equal("Write plain English.", shell.StandingInstructions.General.Text);
    }, Token);

    [Fact]
    public Task The_page_says_when_Sindri_stops_while_it_is_open() => UiThread.Run(async () =>
    {
        var shell = await OnSettings();

        _ = shell.Health.NotRunning("gone");

        Assert.Equal(Labels.InstructionsDown, shell.StandingInstructions.StateText);
    }, Token);
}
