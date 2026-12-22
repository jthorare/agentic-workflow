using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>SnapshotTerminalPaneLocator resolves one-off sessions ('sindri-*') and workflow skill launches ('snd-*') onto the owned launch socket.</summary>
public sealed class SnapshotTerminalPaneLocatorTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task Owned_workflow_launch_session_resolves_to_the_launch_socket()
    {
        var locator = new SnapshotTerminalPaneLocator(new InMemorySessionSnapshot(), new TmuxHostOptions());
        var name = LaunchSessionName.For(A.FirstLaunchId);

        var found = await locator.Find(new SessionRef(AgentId.From("antigravity"), SessionId.From(name)), Token);

        Assert.True(found.IsSuccess, found.IsError ? found.Error.Message : null);
        Assert.Equal((TmuxHostOptions.DefaultSocket, false, name, name, false),
            (found.Value.Socket, found.Value.SocketIsPath, found.Value.Session, found.Value.Pane, found.Value.Foreign));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Invalid_snd_prefix_does_not_bypass_snapshot_lookup()
    {
        var locator = new SnapshotTerminalPaneLocator(new InMemorySessionSnapshot(), new TmuxHostOptions());

        var found = await locator.Find(new SessionRef(AgentId.From("antigravity"), SessionId.From("snd-not-a-launch-id")), Token);

        Assert.True(found.IsError);
        Assert.Equal("SND-AGENT-016", found.Error.Code);
    }
}
