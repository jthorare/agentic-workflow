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

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ShellViewModel> OnWorkshop()
    {
        _records.Write(A.Record());
        var shell = new ShellViewModel(_records, _server, new FakeTimeProvider(A.Noon), new Preferences(new InMemoryPreferencesStore()), new FakeClipboard(), window: WindowPorts.None with { Web = _engine });
        await shell.Restore(Token);
        shell.GoTo(PageId.Workshop);
        return shell;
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
        var shell = await OnWorkshop();
        shell.Workshop.AddressText = "localhost:5173";
        shell.Workshop.Open();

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
        _server.RemoteAnswer = new RouteAnswer(HttpStatusCode.OK, """{"enabled":true,"listening":true,"closedReason":null,"remotePort":7423,"tunnel":"","devices":[]}""");
        var shell = await OnWorkshop();
        _ = shell.Run(Token);
        for (var i = 0; i < 400 && shell.Health.ApiUrl() is null; i++)
        {
            await Task.Delay(25, Token);
        }

        var own = Assert.IsType<Uri>(shell.Health.ApiUrl()).Port;

        foreach (var port in new[] { own, 7423 })
        {
            shell.Workshop.AddressText = port.ToString(CultureInfo.InvariantCulture);
            shell.Workshop.Open();
            Assert.Equal("That address is Sindri itself. The Workshop shows other apps.", shell.Workshop.Line);
        }

        Assert.Empty(_engine.Pages);
    }, Token);
}
