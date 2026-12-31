using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.StreamMcpCatalog;

/// <summary>Subscribe to tool list changes for one connected gateway.</summary>
internal sealed record StreamMcpCatalogRequest() : IQuery<StreamMcpCatalogResponse>;
