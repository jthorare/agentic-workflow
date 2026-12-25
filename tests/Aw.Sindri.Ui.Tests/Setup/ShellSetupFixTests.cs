using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Setup;

/// <summary>The setup checklist's fixes that only the shell can do (#3054): a page to open, and Sindri to start.</summary>
[Lane(TestLane.Unit)]
public sealed class ShellSetupFixTests
{
    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeSindriApi _server = new()
    {
        Catalog = RouteAnswer.SpecShaped("commands", "extra-approve-all-ready"),
        NeedsYouView = RouteAnswer.Api("needs-you", "empty"),
        SetupAnswer = SetupFixture.Answer("first-run"),
    };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ShellViewModel> Connected()
    {
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard(), window: WindowPorts.None with { Starter = new SetupCountingStarter() });
        await shell.Restore(Token);
        _ = shell.Run(Token);
        await ShellWait.Until(shell, () => shell.State == ShellState.Normal && shell.Setup.Steps.Count > 0, Token);
        return shell;
    }

    [Fact]
    public Task The_accounts_steps_button_opens_Connections() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        var action = shell.Setup.Steps.Single(s => string.Equals(s.Id, "sources", StringComparison.Ordinal)).Action!;

        action.Open();

        Assert.Equal((true, "Connect an account", PageId.Connections), (action.IsInApp, action.Label, shell.CurrentPage));
    }, Token);

    [Fact]
    public Task The_checklist_is_given_the_shells_start() => UiThread.Run(async () =>
    {
        var shell = await Connected();

        Assert.Same(shell.Start, shell.Setup.Starter);
    }, Token);
}
