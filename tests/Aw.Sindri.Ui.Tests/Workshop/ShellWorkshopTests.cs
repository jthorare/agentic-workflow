using System.Globalization;
using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>The Workshop in the shell: the palette opens it, it is not a tab, and its web page lives only while the window shows it.</summary>
[Lane(TestLane.Unit)]
public sealed class ShellWorkshopTests
{
    private readonly InMemoryEndpointRecords _records = new();
    private readonly FakeWebEngine _engine = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };

    private const string Own = "That address is Sindri itself. The Workshop shows other apps.";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ShellViewModel> OnWorkshop()
    {
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard(), window: WindowPorts.None with { Web = _engine });
        await shell.Restore(Token);
        shell.GoTo(PageId.Workshop);
        return shell;
    }

    private async Task<ShellViewModel> Connected()
    {
        _server.RemoteAnswer = new RouteAnswer(HttpStatusCode.OK, """{"enabled":true,"listening":true,"closedReason":null,"remotePort":7423,"tunnel":"","devices":[]}""");
        var shell = await OnWorkshop();
        _ = shell.Run(Token);
        for (var i = 0; i < 400 && shell.Health.ApiUrl() is null; i++)
        {
            await Task.Delay(25, Token);
        }

        return shell;
    }

    private static void Open(ShellViewModel shell, int port)
    {
        shell.Workshop.AddressText = port.ToString(CultureInfo.InvariantCulture);
        shell.Workshop.Open();
    }

    [Fact]
    public Task The_Workshop_is_a_page_that_is_not_a_tab() => UiThread.Run(async () =>
    {
        var shell = await OnWorkshop();

        Assert.Equal((PageId.Workshop, true, "Workshop"), (shell.CurrentPage, shell.IsWorkshop, shell.PageName));
        Assert.DoesNotContain(shell.Navigation, n => n.Page == PageId.Workshop);
        Assert.True(shell.IsFixedPage);
        shell.Palette.Open();
        Assert.Contains(shell.Palette.Sections.SelectMany(s => s.Entries), e => string.Equals(e.Label, "Workshop", StringComparison.Ordinal) && !e.HasKey);
    }, Token);

    [Fact]
    public Task Another_page_or_a_hidden_window_takes_the_web_page_out() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        Open(shell, 5173);

        shell.GoTo(PageId.Home);
        Assert.True(_engine.Pages[0].IsClosed);

        shell.GoTo(PageId.Workshop);
        shell.WindowShown(shown: false);
        Assert.True(_engine.Pages[1].IsClosed);

        shell.GoTo(PageId.Home);
        shell.GoTo(PageId.Workshop);
        Assert.Equal(2, _engine.Pages.Count);   // the window is still hidden

        shell.WindowShown(shown: true);
        Assert.False(_engine.Pages[2].IsClosed);
    }, Token);

    [Fact]
    public Task Neither_port_of_the_running_Sindri_opens() => UiThread.Run(async () =>
    {
        var shell = await Connected();
        var own = Assert.IsType<Uri>(shell.Health.ApiUrl()).Port;

        foreach (var port in new[] { own, 7423 })
        {
            Open(shell, port);
            Assert.Equal(Own, shell.Workshop.Line);
        }

        Assert.Empty(_engine.Pages);
    }, Token);

    [Fact]
    public Task An_address_opens_once_Sindris_own_ports_are_known() => UiThread.Run(async () =>
    {
        _server.RemoteGate = new TaskCompletionSource();
        var shell = await Connected();

        Open(shell, 5173);
        Assert.Equal((0, "Opening localhost:5173…"), (_engine.Pages.Count, shell.Workshop.Line));

        Open(shell, 7423);
        _server.RemoteGate.SetResult();
        await Settled(() => string.Equals(shell.Workshop.Line, Own, StringComparison.Ordinal));
        Assert.Empty(_engine.Pages);   // only the newest address counts

        Open(shell, 5173);
        Assert.Equal(["go http://localhost:5173/"], Assert.Single(_engine.Pages).Calls);
    }, Token);

    [Fact]
    public Task Leaving_while_the_ports_are_read_opens_nothing() => UiThread.Run(async () =>
    {
        _server.RemoteGate = new TaskCompletionSource();
        var shell = await Connected();
        Open(shell, 5173);

        shell.GoTo(PageId.Home);
        _server.RemoteGate.SetResult();
        await Task.Delay(100, Token);

        Assert.Empty(_engine.Pages);
    }, Token);

    [Fact]
    public Task Before_Sindri_is_connected_an_address_waits_for_the_next_try() => UiThread.Run(async () =>
    {
        var shell = await OnWorkshop();

        Open(shell, 5173);

        Assert.Empty(_engine.Pages);
        Assert.Equal("Sindri is still connecting. Open the address again in a moment.", shell.Workshop.Line);
    }, Token);

    private static async Task Settled(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++)
        {
            await Task.Delay(10, Token);
        }
    }
}
