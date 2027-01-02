using System.Reflection;
using System.Text.Json.Serialization;
using Aw.Kernel.Services;
using Aw.Sindri.Host;
using Aw.Sindri.Tests.Cqrs;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Server;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;

namespace Aw.Sindri.Tests.JsonContexts;

/// <summary>The package's JSON contexts (issue 5664): together they hold every route's types, and no type sits in two.</summary>
public sealed class JsonContextsTests : IDisposable
{
    // Service responses that no route writes as they are: each one is mapped to a wire type, streamed or served as bytes.
    // A request record is checked only when a route reads it from a body: a GET builds it from the path and the query.
    private static readonly string[] _neverWritten =
    [
        "FindTerminalPaneResponse", "KeepTodoResponse", "KeepTodoUndoResponse", "LensesAnswer",
        "PairDeviceResponse", "RemoteAppAsset", "ScanReposResponse", "StreamEventsResponse", "StreamMcpCatalogResponse",
        "String[]",   // the repeated query values of the context reads
    ];

    private readonly TempHome _home = new();

    public void Dispose() => _home.Dispose();

    [Fact, Trait("Lane", "integration")]
    public async Task JsonContexts_cover_every_route_type()
    {
        await using var app = LoopbackBinding.Build([], n => n == "AW_SINDRI_HOME" ? _home.Path : null, TimeProvider.System, NoTemporal.Use);
        _ = Pipeline.Configure(app);
        var endpoints = new CompositeEndpointDataSource(((IEndpointRouteBuilder)app).DataSources).Endpoints.OfType<RouteEndpoint>().ToList();
        var options = SindriJson.CreateOptions();

        var types = endpoints.SelectMany(RouteTypes).Distinct().ToList();
        var unknown = types.Where(t => !options.TryGetTypeInfo(t, out _)).ToList();
        var missing = unknown.Where(t => !_neverWritten.Contains(t.Name, StringComparer.Ordinal)).Select(t => t.ToString()).Order(StringComparer.Ordinal).ToList();

        Assert.NotEmpty(types);
        Assert.True(missing.Count == 0, "no context has:\n" + string.Join('\n', missing));
        Assert.Equal(_neverWritten, unknown.Select(t => t.Name).Where(n => _neverWritten.Contains(n, StringComparer.Ordinal)).Order(StringComparer.Ordinal), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void JsonContexts_have_no_type_twice()
    {
        // Every Sindri*JsonContext the assembly declares, so one that SindriJson forgets is still checked. The other contexts have their own options.
        var contexts = typeof(SindriJson).Assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(JsonSerializerContext)) && t.Name.StartsWith("Sindri", StringComparison.Ordinal))
            .ToList();

        var twice = contexts.SelectMany(c => Declared(c).Distinct().Select(t => (Type: t, Context: c.Name)))
            .GroupBy(x => x.Type)
            .Where(g => g.Skip(1).Any())
            .Select(g => g.Key + ": " + string.Join(", ", g.Select(x => x.Context)))
            .ToList();

        Assert.True(twice.Count == 0, "declared in two contexts:\n" + string.Join('\n', twice));
        Assert.Equal(
            contexts.Select(c => c.Name).Order(StringComparer.Ordinal),
            SindriJson.Contexts.Select(c => c.GetType().Name).Order(StringComparer.Ordinal));
    }

    private static IEnumerable<Type> Declared(Type context) => context.GetCustomAttributesData()
        .Where(a => a.AttributeType == typeof(JsonSerializableAttribute))
        .Select(a => (Type)a.ConstructorArguments[0].Value!);

    private static IEnumerable<Type> RouteTypes(RouteEndpoint endpoint)
    {
        if (EndpointCqrsRules.IsMcp(endpoint))
        {
            yield break;   // the MCP SDK's own protocol types
        }

        foreach (var body in endpoint.Metadata.OfType<IAcceptsMetadata>())
        {
            if (body.RequestType is { } request)
            {
                yield return request;
            }
        }

        foreach (var produced in endpoint.Metadata.OfType<IProducesResponseTypeMetadata>())
        {
            if (produced.Type is { } response && response != typeof(void))
            {
                yield return response;
            }
        }

        var service = endpoint.Metadata.OfType<MethodInfo>().SelectMany(m => m.GetParameters()).Select(p => p.ParameterType)
            .FirstOrDefault(t => t.IsGenericType && t.GetGenericTypeDefinition() == typeof(IService<,>));
        if (service is not null)
        {
            yield return service.GenericTypeArguments[1];
        }
    }
}
