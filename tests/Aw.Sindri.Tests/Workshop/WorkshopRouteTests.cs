using System.Security.Cryptography;
using Aw.Sindri.Core.Workshop.Learn;
using Aw.Sindri.Infrastructure.Workshop;
using Aw.Sindri.Infrastructure.Workshop.Learn;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Workshop;

[Trait("Lane", "integration")]
public sealed class WorkshopRouteTests : IDisposable
{
    private readonly TempHome _home = new();
    private readonly IWorkshopRouteProber _routes = new WorkshopRouteProber(new WorkshopFactStore());

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _home.Dispose();

    [Fact]
    public async Task A_page_and_its_layout_are_hashed_and_a_change_to_either_invalidates_the_proof()
    {
        using var server = new AnsweringProgram(0);
        var layout = Put("app/layout.tsx");
        var page = Put("app/orders/page.tsx");
        _ = Put("app/[id]/page.tsx");
        _ = Put("app/ignored/readme.md");

        await _routes.Probe(_home.RealPath, server.Origin, null, Token);

        var fact = Assert.Single(_routes.Read(_home.RealPath));
        Assert.Equal("/orders", fact.Path);
        Assert.Equal(RouteFactState.Proven, fact.State);
        Assert.Equal(2, fact.SourceHashes.Count);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData("source"u8)), fact.SourceHashes["app/orders/page.tsx"]);
        Assert.Equal(1, server.Answered);
        await File.WriteAllTextAsync(layout, "edited", Token);
        Assert.Equal(RouteFactState.Stale, Assert.Single(_routes.Read(_home.RealPath)).State);
        await _routes.Probe(_home.RealPath, server.Origin, null, Token);
        Assert.Equal(RouteFactState.Proven, Assert.Single(_routes.Read(_home.RealPath)).State);
        File.Delete(page);
        Assert.Equal(RouteFactState.Stale, Assert.Single(_routes.Read(_home.RealPath)).State);
    }

    [Fact]
    public async Task Only_the_open_server_folder_is_probed_and_a_link_outside_it_cannot_supply_a_page()
    {
        using var server = new AnsweringProgram(0);
        _ = Put("repo/web/src/pages/about/index.tsx");
        _ = Put("repo/pages/other.js");
        var outside = Path.Combine(_home.RealPath, "other.js");
        await File.WriteAllTextAsync(outside, "outside", Token);
        _ = File.CreateSymbolicLink(Path.Combine(_home.RealPath, "repo/web/src/pages/link.js"), outside);
        var tree = Path.Combine(_home.RealPath, "repo");
        await _routes.Probe(tree, server.Origin, "web", Token);
        Assert.Equal("/about", Assert.Single(_routes.Read(tree)).Path);
        Assert.Empty(_routes.Read(_home.RealPath));
    }

    [Theory]
    [InlineData(302)]
    [InlineData(404)]
    [InlineData(500)]
    public async Task Errors_and_redirects_do_not_prove_a_route(int status)
    {
        using var server = new AnsweringProgram(0, status);
        _ = Put("pages/about.tsx");
        await _routes.Probe(_home.RealPath, server.Origin, null, Token);
        Assert.Empty(_routes.Read(_home.RealPath));
        Assert.Equal(1, server.Answered);
    }

    [Theory]
    [InlineData("http://192.0.2.1:1234")]
    [InlineData("http://example.invalid")]
    [InlineData("http://user@127.0.0.1:1234")]
    [InlineData("file:///")]
    public async Task A_probe_requires_a_loopback_origin(string url)
    {
        _ = Put("pages/about.tsx");
        await Assert.ThrowsAsync<ArgumentException>(async () => await _routes.Probe(_home.RealPath, new Uri(url), null, Token));
    }

    private string Put(string relative)
    {
        var file = Path.Combine(_home.RealPath, relative);
        _ = Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "source");
        return file;
    }
}
