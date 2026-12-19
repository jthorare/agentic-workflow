using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Tests.Callers;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// Two hosts behind two tunnels (127.0.0.1:7411 and 127.0.0.1:7412) share one cookie jar in a browser, because cookies ignore ports. Each install names its
/// device cookie after its own install id, so pairing with the second host leaves the first host's cookie alone, and one request carrying both works on both.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class TwoInstallsCookieTests
{
    private static readonly (string Name, string Value) _marker = (RemoteRequestRules.MarkerHeader, RemoteRequestRules.MarkerValue);

    [Fact]
    public async Task Each_install_sets_and_reads_its_own_cookie_name()
    {
        var (first, second) = (new RemoteHost(), new RemoteHost());
        await first.InitializeAsync();
        await second.InitializeAsync();
        try
        {
            _ = await first.On();
            _ = await second.On();

            var one = await Pair(first);
            var two = await Pair(second);
            var jar = ("Cookie", $"{one.Name}={one.Value}; {two.Name}={two.Value}");   // what a browser sends to either port
            var onFirst = await first.Remote.Ask(CallerRequests.Get("/app/session", jar));
            var onSecond = await second.Remote.Ask(CallerRequests.Get("/app/session", jar));
            var swapped = await second.Remote.Ask(CallerRequests.Get("/app/session", ("Cookie", $"{two.Name}={one.Value}")));

            Assert.NotEqual(first.InstallId, second.InstallId);
            Assert.NotEqual(one.Name, two.Name);
            Assert.Equal(RemoteRequestRules.CookieName + "_" + first.InstallId[..8], one.Name);
            Assert.Equal("first", JsonDocument.Parse(onFirst.Body).RootElement.GetProperty("name").GetString());
            Assert.Equal("second", JsonDocument.Parse(onSecond.Body).RootElement.GetProperty("name").GetString());
            Assert.Equal((HttpStatusCode.Unauthorized, "SND-REMOTE-001"), (swapped.Status, swapped.Code));

            async Task<(string Name, string Value)> Pair(RemoteHost host)
            {
                var name = ReferenceEquals(host, first) ? "first" : "second";
                using var paired = await host.Remote.SendAsync(
                    CallerRequests.Post("/app/pair", JsonSerializer.Serialize(new { code = await host.MintCode(), name }), ("Origin", host.RemoteOrigin), _marker), TestContext.Current.CancellationToken);
                Assert.Equal(HttpStatusCode.OK, paired.StatusCode);
                var cookie = Assert.Single(paired.Headers.GetValues("Set-Cookie"));
                var (equals, end) = (cookie.IndexOf('=', StringComparison.Ordinal), cookie.IndexOf(';', StringComparison.Ordinal));
                return (cookie[..equals], cookie[(equals + 1)..end]);
            }
        }
        finally
        {
            await first.DisposeAsync();
            await second.DisposeAsync();
        }
    }
}
