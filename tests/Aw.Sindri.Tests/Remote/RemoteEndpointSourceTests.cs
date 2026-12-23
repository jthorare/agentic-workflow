using Aw.Kernel.Testing;
using Aw.Sindri.Host.Remote;

namespace Aw.Sindri.Tests.Remote;

/// <summary>Which ports the remote gate guards: every port that was ever the remote one in this process.</summary>
[Lane(TestLane.Unit)]
public sealed class RemoteEndpointSourceTests
{
    [Fact]
    public void A_port_stays_a_remote_one_after_remote_access_closed_or_moved()
    {
        var source = new RemoteEndpointSource();
        Assert.False(source.WasOpened(41001));

        source.Set("http://127.0.0.1:41001");
        source.Set(url: null);
        source.Set("http://127.0.0.1:41002");

        Assert.Equal((true, true, false), (source.WasOpened(41001), source.WasOpened(41002), source.WasOpened(7410)));
    }
}
