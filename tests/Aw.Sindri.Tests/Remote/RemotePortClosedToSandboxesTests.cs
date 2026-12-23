using System.Net;
using System.Text.RegularExpressions;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Infrastructure.Sandbox;
using Aw.Sindri.Tests.Sandbox.Egress;
using Req = Aw.Sindri.Testing.Sandbox.SandboxRequests;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// Which sandboxed agents can connect to the remote port (REQ-12). A sandbox reaches the host through two loopback ports, Sindri's and the egress proxy's; the
/// proxy dials 80 and 443 only; and the remote port may be none of those. So no rule has to name the remote port to keep it out. One agent is different: on macOS
/// the profile opens all of localhost to Antigravity, so it CAN connect, and pairing is the barrier there (<see cref="RemotePortHistoryAndLogTests"/>,
/// <see cref="RemotePairCodeSecrecyTests"/>).
/// </summary>
[Lane(TestLane.Unit)]
public sealed partial class RemotePortClosedToSandboxesTests
{
    private const int SindriPort = 7480;
    private const int ProxyPort = 41234;

    [Fact]
    public void The_bubblewrap_network_namespace_forwards_sindris_port_and_the_proxys_and_no_other()
    {
        var script = EgressInit.Render(new PlanNetwork(NetworkMode.Enforce, [], SindriPort, ProxyPort, "/run/user/1000/sindri/a1b2c3d4"), "socat", "/dev/null");

        var listened = Listen.Matches(script).Select(static m => int.Parse(m.Groups["port"].Value, System.Globalization.CultureInfo.InvariantCulture)).Order().ToArray();

        Assert.Equal([SindriPort, ProxyPort], listened);
        Assert.DoesNotContain(RemotePorts.Default, listened);
    }

    [Fact]
    public void The_seatbelt_profile_of_the_default_agent_allows_sindris_port_and_the_proxys_and_no_other()
    {
        var plan = SandboxPlanner.Build(SandboxMechanism.Seatbelt, Req.WriteScope).Value;

        var profile = SeatbeltProfile.Render(plan, Req.RunArea, canonical: null);
        var allowed = LoopbackPort.Matches(profile).Select(static m => int.Parse(m.Groups["port"].Value, System.Globalization.CultureInfo.InvariantCulture)).Distinct().Order().ToArray();

        Assert.Contains("(deny network*)", profile, StringComparison.Ordinal);
        Assert.Equal([plan.Network.SindriPort, plan.Network.ProxyPort], allowed);
        Assert.DoesNotContain(RemotePorts.Default, allowed);
    }

    [Fact]
    public void On_macos_the_sandbox_does_not_keep_antigravity_from_the_remote_port()
    {
        var plan = SandboxPlanner.Build(SandboxMechanism.Seatbelt, Req.WriteScope with { Target = AgentId.From("antigravity") }).Value;

        var profile = SeatbeltProfile.Render(plan, Req.RunArea, canonical: null);

        // why: its language server needs 127.0.0.1:0, and macOS has no network namespace; a change here changes what docs/sindri/remote.md tells the owner
        Assert.Contains("(allow network-outbound (remote ip \"localhost:*\"))", profile, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("localhost")]
    [InlineData("host.example")]
    public async Task The_egress_proxy_dials_no_host_on_the_remote_port_even_when_a_group_lists_the_host(string host)
    {
        var policy = new EgressPolicy([new PlanGroup("listed", ["127.0.0.1", "localhost", "host.example"])],
            new FakeEgressResolver(new Dictionary<string, IPAddress[]>(StringComparer.Ordinal) { ["host.example"] = [IPAddress.Loopback], ["localhost"] = [IPAddress.Loopback] }));

        var decision = await policy.Decide(host, RemotePorts.Default, TestContext.Current.CancellationToken);

        Assert.Equal(EgressVerdict.Denied, decision.Verdict);
    }

    [Theory]
    [InlineData(SindriPort)]
    [InlineData(80)]
    [InlineData(443)]
    public void The_remote_port_can_be_none_of_the_ports_a_sandbox_reaches(int port) => Assert.NotNull(RemotePorts.Refusal(port, SindriPort));

    [GeneratedRegex(@"TCP-LISTEN:(?<port>\d+),", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Listen { get; }

    [GeneratedRegex("\"localhost:(?<port>\\d+)\"", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex LoopbackPort { get; }
}
