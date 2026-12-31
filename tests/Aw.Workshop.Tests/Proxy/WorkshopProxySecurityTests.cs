using System.Net;
using Aw.Workshop.Infrastructure.Proxy;

namespace Aw.Workshop.Tests.Proxy;

[Trait("Lane", "unit")]
public sealed class WorkshopProxySecurityTests
{
    [Theory]
    [InlineData("192.168.1.1")]
    [InlineData("10.1.2.3")]
    [InlineData("172.16.1.1")]
    [InlineData("169.254.169.254")]
    [InlineData("0.0.0.0")]
    [InlineData("::")]
    [InlineData("example.org")]
    public void Rejects_non_loopback_upstreams_without_resolving_names(string host) =>
        Assert.False(LoopbackWorkshopProxy.IsValidLoopbackHost(host));

    [Theory]
    [InlineData("[::1]:7450", true)]
    [InlineData("[::1]:7451", false)]
    [InlineData("[::]:7450", false)]
    [InlineData("example.org:7450", false)]
    public void Host_and_origin_follow_the_bound_listener(string authority, bool allowedOnV6)
    {
        var request = new HttpRequestHead("GET", "/", "HTTP/1.1", [new("Host", authority), new("Origin", "http://" + authority)]);
        var ipv4 = new IPEndPoint(IPAddress.Loopback, 7450);
        var ipv6 = new IPEndPoint(IPAddress.IPv6Loopback, 7450);
        Assert.False(ProxyAuth.IsValidHost(request, ipv4));
        Assert.False(ProxyAuth.IsValidOrigin(request, ipv4));
        Assert.Equal(allowedOnV6, ProxyAuth.IsValidHost(request, ipv6));
        Assert.Equal(allowedOnV6, ProxyAuth.IsValidOrigin(request, ipv6));
    }

    [Fact]
    public void Only_application_cookies_reach_the_upstream()
    {
        Assert.Null(ProxyAuth.StripProxyCookie("__sindri_workshop=a"));
        Assert.Equal("theme=dark", ProxyAuth.StripProxyCookie("__sindri_workshop=a; theme=dark; __sindri_workshop=b"));
    }
}
