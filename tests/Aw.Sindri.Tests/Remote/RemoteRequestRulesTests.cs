using Aw.Kernel.Testing;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// The remote port's request rules for plain loopback http behind an ssh tunnel (issue 5561): the Host must be a loopback name on any port (a rebound DNS name
/// isn't), an Origin must be this page's own, and a cookie may not write or open a socket without one.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class RemoteRequestRulesTests
{
    [Theory]
    [InlineData("127.0.0.1:7411")]
    [InlineData("127.0.0.1:18494")]   // the tunnel's local port needn't be the remote port
    [InlineData("localhost:7411")]
    [InlineData("LOCALHOST:7411")]
    [InlineData("[::1]:7411")]
    [InlineData("127.0.0.1")]
    public void A_loopback_host_on_any_port_is_allowed(string host) => Assert.True(RemoteRequestRules.HostAllowed(host));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("attacker.example:7411")]   // DNS rebinding: the name resolves to 127.0.0.1, the Host header still names the attacker
    [InlineData("127.0.0.1.attacker.example:7411")]
    [InlineData("localhost.attacker.example")]
    [InlineData("127.0.0.2:7411")]
    [InlineData("192.168.1.5:7411")]
    [InlineData("127.0.0.1:0")]
    [InlineData("127.0.0.1:99999")]
    [InlineData("127.0.0.1:74x1")]
    [InlineData("user@127.0.0.1:7411")]
    public void Any_other_host_is_refused(string? host) => Assert.False(RemoteRequestRules.HostAllowed(host));

    [Theory]
    [InlineData(null, "127.0.0.1:7411")]
    [InlineData("http://127.0.0.1:7411", "127.0.0.1:7411")]
    [InlineData("http://localhost:18494", "localhost:18494")]
    public void No_origin_or_this_pages_own_origin_is_allowed(string? origin, string host) => Assert.True(RemoteRequestRules.OriginAllowed(origin, host));

    [Theory]
    [InlineData("http://127.0.0.1:3000", "127.0.0.1:7411")]   // another page on localhost, another port
    [InlineData("http://localhost:7411", "127.0.0.1:7411")]   // same port, another name: another origin
    [InlineData("https://127.0.0.1:7411", "127.0.0.1:7411")]
    [InlineData("http://attacker.example", "127.0.0.1:7411")]
    [InlineData("null", "127.0.0.1:7411")]
    [InlineData("", "127.0.0.1:7411")]
    public void Any_other_origin_is_refused(string origin, string host) => Assert.False(RemoteRequestRules.OriginAllowed(origin, host));

    [Theory]
    [InlineData(null, true)]
    [InlineData("same-origin", true)]
    [InlineData("none", true)]
    [InlineData("same-site", false)]   // another port of 127.0.0.1 is the same site
    [InlineData("cross-site", false)]
    public void Only_a_same_origin_or_typed_address_fetch_is_allowed(string? fetchSite, bool allowed) =>
        Assert.Equal(allowed, RemoteRequestRules.FetchSiteAllowed(fetchSite));

    [Theory]
    [InlineData("GET", false, false)]
    [InlineData("HEAD", false, false)]
    [InlineData("GET", true, true)]   // a WebSocket upgrade: the browser always sends Origin on it
    [InlineData("POST", false, true)]
    [InlineData("PUT", false, true)]
    [InlineData("DELETE", false, true)]
    [InlineData("QUERY", false, true)]   // a read with a body: a browser sends Origin on it too
    public void A_cookie_needs_an_origin_to_write_or_to_open_a_socket(string method, bool upgrade, bool needs) =>
        Assert.Equal(needs, RemoteRequestRules.CookieNeedsOrigin(method, upgrade));

    [Fact]
    public void The_names_a_client_sends_are_fixed() =>
        Assert.Equal(("X-Sindri-Remote", "1", "sindri_device"), (RemoteRequestRules.MarkerHeader, RemoteRequestRules.MarkerValue, RemoteRequestRules.CookieName));
}
