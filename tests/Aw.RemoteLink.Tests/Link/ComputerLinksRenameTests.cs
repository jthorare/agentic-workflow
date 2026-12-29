using Aw.RemoteLink.Core;
using Aw.RemoteLink.Tests.Support;

namespace Aw.RemoteLink.Tests.Link;

/// <summary>A new name is the same computer to the link; a new host, user or port is not.</summary>
[Trait("Lane", "unit")]
public sealed class ComputerLinksRenameTests
{
    [Fact]
    public async Task A_new_name_keeps_the_connected_link()
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        var link = f.Link;

        var renamed = f.Rig.Links.For(f.Rig.Typed with { Name = "Den" });

        Assert.True(renamed.IsSuccess, renamed.IsError ? renamed.Error.Message : string.Empty);
        Assert.Same(link, renamed.Value);
        Assert.Equal(LinkPhase.Connected, link.State.Phase);
    }

    [Theory]
    [InlineData("other.local", "joi", 22)]
    [InlineData("laptop.local", "ana", 22)]
    [InlineData("laptop.local", "joi", 2222)]
    public async Task A_new_host_user_or_port_needs_a_new_link_that_checks_the_host_key(string host, string user, int port)
    {
        var f = new LinkFixture();
        _ = await f.Connected();
        var link = f.Link;
        var changed = f.Rig.Typed with { Host = host, User = user, Port = port };

        var whileUp = f.Rig.Links.For(changed);
        Assert.True(whileUp.IsError);
        Assert.Equal(RemoteLinkErrors.Busy.Code, whileUp.Error.Code);

        _ = await link.Disconnect();
        f.Machine.HostKey = f.Machine.HostKey with { Sha256 = "anotherfingerprint" };
        var fresh = f.Rig.Links.For(changed).Value;
        Assert.NotSame(link, fresh);
        var state = LinkFixture.Unwrap(await fresh.Connect(LinkFixture.Ct));

        Assert.Equal(LinkPhase.CheckingHostKey, state.Phase);
        Assert.True(state.HostKey?.IsChanged);
    }
}
