using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Connections;

/// <summary>Which host the app shows: the preference, the head's selection, the section's In use mark and the Not running card's remote line.</summary>
[Lane(TestLane.Unit)]
public sealed class RemoteHostsShellTests
{
    private readonly InMemoryEndpointRecords _records = new();
    private readonly InMemoryPreferencesStore _store = new();
    private readonly FakeRemoteHosts _port = new();
    private readonly CurrentHostSelection _selection = new();
    private readonly FakeSindriApi _server = new() { Catalog = RouteAnswer.Api("commands", "catalog"), NeedsYouView = RouteAnswer.Api("needs-you", "empty") };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<ShellViewModel> Shell(bool withSelection = true)
    {
        _records.Write(A.Record());
        var ports = WindowPorts.None with { RemoteHosts = _port, HostSelection = withSelection ? _selection : null };
        var shell = new ShellViewModel(_records, _server, new FakeTimeProvider(A.Noon), new Preferences(_store), new FakeClipboard(), window: ports);
        await shell.Restore(Token);
        return shell;
    }

    [Fact]
    public Task A_new_app_shows_this_computer() => UiThread.Run(async () =>
    {
        var shell = await Shell();

        Assert.Equal((null, false, true, string.Empty), (shell.CurrentHost, shell.IsRemoteHost, shell.IsThisComputer, shell.NotConnectedHostText));
        Assert.Null(_selection.Host);
    }, Token);

    [Fact]
    public Task Use_this_host_stores_the_preference_and_moves_the_heads_selection() => UiThread.Run(async () =>
    {
        var shell = await Shell();

        shell.UseHost("box");
        await shell.Connections.Remote!.Load(Token);

        Assert.Equal(("box", true, "Showing box (not connected)."), (shell.CurrentHost, shell.IsRemoteHost, shell.NotConnectedHostText));
        Assert.Equal("box", _selection.Host);
        Assert.Equal("box", shell.Connections.Remote.CurrentHost);
        Assert.Equal("Use this computer, leaves box", shell.UseThisComputerName);
        Assert.Equal("box", (await new Preferences(_store).Load(Token)).CurrentHost);
    }, Token);

    [Fact]
    public Task Use_this_computer_clears_the_preference_and_the_selection() => UiThread.Run(async () =>
    {
        var shell = await Shell();
        shell.UseHost("box");

        shell.UseHost(host: null);

        Assert.Equal((null, true), (shell.CurrentHost, shell.IsThisComputer));
        Assert.Null(_selection.Host);
        await shell.Connections.Remote!.Load(Token);
        Assert.Null((await new Preferences(_store).Load(Token)).CurrentHost);
    }, Token);

    [Fact]
    public Task The_choice_survives_a_restart_and_reaches_the_selection_before_anything_reads() => UiThread.Run(async () =>
    {
        var first = await Shell();
        first.UseHost("box");
        var selection = new CurrentHostSelection();
        _records.Write(A.Record());
        var ports = WindowPorts.None with { RemoteHosts = _port, HostSelection = selection };

        var second = new ShellViewModel(_records, _server, new FakeTimeProvider(A.Noon), new Preferences(_store), new FakeClipboard(), window: ports);
        await second.Restore(Token);

        Assert.Equal(("box", "box"), (selection.Host, second.CurrentHost));
        Assert.Equal("This app is showing box.", second.Connections.Remote!.ShowingText);
    }, Token);

    [Fact]
    public Task A_name_that_cant_be_a_host_is_not_stored() => UiThread.Run(async () =>
    {
        var shell = await Shell();

        shell.UseHost("-oProxyCommand=x");

        Assert.Null(shell.CurrentHost);
        Assert.Null(_selection.Host);
    }, Token);

    [Fact]
    public Task A_head_that_cant_switch_never_shows_a_remote_host() => UiThread.Run(async () =>
    {
        var shell = await Shell(withSelection: false);

        shell.UseHost("box");

        Assert.Equal((null, false), (shell.CurrentHost, shell.IsRemoteHost));
    }, Token);

    [Fact]
    public Task Opening_the_Connections_page_reads_the_hosts() => UiThread.Run(async () =>
    {
        _port.Hosts.Add(new RemoteHostRow("box", RemoteHostPhase.Disconnected));
        var shell = await Shell();

        shell.GoTo(PageId.Connections);
        for (var i = 0; i < 200 && shell.Connections.Remote!.Rows.Count == 0; i++)
        {
            await Task.Delay(5, Token);
        }

        Assert.Equal(["box"], shell.Connections.Remote!.Rows.Select(r => r.Host));
    }, Token);
}
