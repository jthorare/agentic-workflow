using Avalonia.Controls;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Navigation;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Views;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Frames.Tests.Views;

/// <summary>Key frames for the Connections page's Remote hosts section at 1440 px wide, against the in-memory remote hosts port: empty, one connected host in use, one that needs the person. Saved under frames/ as remote-hosts-*.png.</summary>
[Lane(TestLane.Integration)]
[Collection(HeadlessWindows.Name)]
public sealed class RemoteHostsFramesTests : FrameHost
{
    private const string Prefix = "remote-hosts-";
    private const string HostKeyReason = "The host key of box isn't known to ssh yet. Fix: run `ssh box` once in a terminal, answer the host key question, then Connect again.";

    private readonly FakeRemoteHosts _port = new();

    private async Task<(Window Window, ShellViewModel Shell)> OnConnections()
    {
        RemoteHosts = _port;
        var (window, shell) = await Connected(width: 1440, height: 900);
        shell.GoTo(PageId.Connections);
        await Until(window, () => shell.Connections.Drawn > 0 && shell.Connections.Remote is { } remote && remote.Rows.Count == _port.Hosts.Count, "the Remote hosts section never read the hosts");
        return (window, shell);
    }

    [Fact]
    public Task With_no_host_the_section_says_how_to_add_one() => OnUi(async () =>
    {
        var (window, _) = await OnConnections();

        Assert.True(Visible(window, "RemoteHostsEmpty"));
        Assert.Equal("No hosts yet. Add one to use the Sindri that runs on another computer over ssh.", Named<TextBlock>(window, "RemoteHostsEmpty").Text);
        Assert.False(Visible(window, "RemoteHostsPanel"));
        Assert.True(Visible(window, "RemoteHostsAdd"));
        Frame(window, "empty", Prefix);
    });

    [Fact]
    public Task A_connected_host_in_use_says_so_and_offers_Disconnect() => OnUi(async () =>
    {
        _port.Hosts.Add(new RemoteHostRow("box", RemoteHostPhase.Connected, target: "me@10.0.0.2", localPort: 50001, paired: true));
        var (window, shell) = await OnConnections();

        shell.UseHost("box");
        Settle(window);

        Assert.Equal("Connected", shell.Connections.Remote!.Rows[0].ChipText);
        Assert.True(Visible(window, "RemoteHostChip"));
        Assert.True(Visible(window, "RemoteHostInUse"));
        Assert.False(Visible(window, "RemoteHostUse"));
        Assert.True(Visible(window, "RemoteHostDisconnect"));
        Assert.True(Visible(window, "RemoteHostsShowing"));
        Frame(window, "in-use", Prefix);
    });

    [Fact]
    public Task A_host_that_needs_the_person_shows_the_keepers_reason() => OnUi(async () =>
    {
        _port.Hosts.Add(new RemoteHostRow("box", RemoteHostPhase.NeedsYou, code: "SND-REMOTE-011", reason: HostKeyReason));
        var (window, _) = await OnConnections();

        Assert.True(Visible(window, "RemoteHostReason"));
        Assert.Contains(HostKeyReason, Named<Border>(window, "RemoteHostReason").GetVisualDescendants().OfType<TextBlock>().Single().Text ?? string.Empty, StringComparison.Ordinal);
        Assert.True(Visible(window, "RemoteHostConnect"));
        Frame(window, "needs-you", Prefix);
    });
}
