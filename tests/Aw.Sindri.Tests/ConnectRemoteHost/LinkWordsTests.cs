using Aw.RemoteLink.Core;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Tunnel;
using Aw.Sindri.Host.RemoteLink;

namespace Aw.Sindri.Tests.ConnectRemoteHost;

public sealed class LinkWordsTests
{
    [Fact, Trait("Lane", "unit")]
    public void A_closed_port_names_the_host_the_reason_and_the_command()
    {
        var said = LinkWords.Of(SshHost.Parse("studio").Value, LinkState.Failed(LinkFailure.PortClosed, "another program holds it"));

        Assert.Equal(SindriErrors.TunnelFailed.Code, said.Code);
        Assert.Equal("the remote port on studio is closed: another program holds it (fix: run 'sindri remote status' there)", said.Message);
    }
}
