using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Mcp;

namespace Aw.Sindri.Features.StreamMcpCatalog;

/// <summary>Open a subscription when the gateway starts reading the catalog stream.</summary>
/// <param name="catalog">The running host's tool catalog changes.</param>
internal sealed class StreamMcpCatalogService(McpCatalogChanges catalog) : IService<StreamMcpCatalogRequest, StreamMcpCatalogResponse>
{
    public ValueTask<Result<StreamMcpCatalogResponse>> Handle(StreamMcpCatalogRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ValueTask.FromResult<Result<StreamMcpCatalogResponse>>(new StreamMcpCatalogResponse(catalog.Subscribe(cancellationToken)));
    }
}
