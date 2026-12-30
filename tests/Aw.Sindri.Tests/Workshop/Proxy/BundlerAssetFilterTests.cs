using Aw.Sindri.Core.Workshop.Proxy;

namespace Aw.Sindri.Tests.Workshop.Proxy;

public sealed class BundlerAssetFilterTests
{
    [Theory, Trait("Lane", "unit")]
    [InlineData("/@fs/workspace/spa-demo/src/main.js")]
    [InlineData("/@id/virtual:plugin-entry")]
    [InlineData("/@vite/client")]
    [InlineData("/@vite/env?v=123")]
    [InlineData("/node_modules/.vite/deps/chunk-abc.js")]
    [InlineData("/apps/web/node_modules/.vite/deps/react.js?v=1")]
    public void Excludes_vite_and_bundler_prefixes(string path) =>
        Assert.True(BundlerAssetFilter.IsExcluded(path));

    [Theory, Trait("Lane", "unit")]
    [InlineData("/assets/app.js.map")]
    [InlineData("/assets/style.css.map?v=2")]
    [InlineData("/src/App.tsx")]
    [InlineData("/src/App.tsx?t=1700000000")]
    [InlineData("/src/main.ts")]
    [InlineData("/src/main.ts?import#section")]
    public void Excludes_source_maps_and_typescript_sources(string path) =>
        Assert.True(BundlerAssetFilter.IsExcluded(path));

    [Theory, Trait("Lane", "unit")]
    [InlineData("/")]
    [InlineData("/api/orders")]
    [InlineData("/api/events?type=ts")]
    [InlineData("/assets/bundle.js")]
    [InlineData("/styles/main.css")]
    [InlineData("/events")]
    [InlineData("")]
    [InlineData(null)]
    public void Allows_application_routes_and_runtime_assets(string? path) =>
        Assert.False(BundlerAssetFilter.IsExcluded(path));
}
