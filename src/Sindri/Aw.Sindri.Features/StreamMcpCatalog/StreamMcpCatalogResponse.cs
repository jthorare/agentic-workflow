namespace Aw.Sindri.Features.StreamMcpCatalog;

/// <summary>The current revision followed by changes until the gateway disconnects.</summary>
/// <param name="Changes">The endpoint writes each change as a separate server-sent event.</param>
internal sealed record StreamMcpCatalogResponse(IAsyncEnumerable<(long Revision, string Reason)> Changes);
