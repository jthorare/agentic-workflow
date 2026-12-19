using Aw.Kernel.Testing;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Host.Remote;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// The routes a paired device reaches, as one reviewed list (issue 5561): the host's whole route table run through <see cref="RemoteRoutes"/>. A new route is
/// closed until someone lists it, and a change to what is open shows up as a diff of the golden file.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class RemoteRoutesTests(RemoteHost host) : IClassFixture<RemoteHost>
{
    private static readonly string[] _methods = ["GET", "POST", "PUT", "PATCH", "DELETE"];

    private IEnumerable<RouteEndpoint> Mapped => host.App.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
        .Where(static e => e.RoutePattern.RawText?.StartsWith("/sindri/test/", StringComparison.Ordinal) != true);

    [Fact]
    public void The_routes_open_to_a_paired_device_match_the_golden_list()
    {
        var routes = host.App.Services.GetRequiredService<RemoteRoutes>();

        var open = Mapped.SelectMany(e => Methods(e).Where(m => routes.Allows(e, m)).Select(m => m + " " + RemoteScope.NormalizeRoute(e.RoutePattern.RawText ?? string.Empty)))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);

        Golden.Match(string.Join('\n', open) + "\n", typeof(RemoteRoutesTests).Assembly, "Golden/Remote/allowed-routes.txt", Normalization.None);
    }

    [Fact]
    public void Every_listed_read_is_a_route_the_host_maps()
    {
        var gets = Mapped.Where(static e => Methods(e).Contains("GET", StringComparer.Ordinal)).Select(static e => RemoteScope.NormalizeRoute(e.RoutePattern.RawText ?? string.Empty)).ToHashSet(StringComparer.Ordinal);

        Assert.Empty(RemoteScope.Reads.Where(read => !gets.Contains(read)));
    }

    [Fact]
    public void Remote_admin_the_profile_the_ledger_and_mcp_are_not_on_the_list()
    {
        var routes = host.App.Services.GetRequiredService<RemoteRoutes>();
        string[] closed = ["/sindri/remote", "/sindri/profile", "/sindri/ledger", "/sindri/mcp", "/sindri/connections", "/sindri/setup", "/sindri/stop", "/sindri/restart"];

        var open = Mapped.Where(e => closed.Any(prefix => (e.RoutePattern.RawText ?? string.Empty).StartsWith(prefix, StringComparison.Ordinal)))
            .Where(e => Methods(e).Any(m => routes.Allows(e, m))).Select(static e => e.RoutePattern.RawText);

        Assert.Empty(open);
    }

    private static IReadOnlyList<string> Methods(RouteEndpoint endpoint) => endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods is { Count: > 0 } named ? [.. named] : _methods;
}
