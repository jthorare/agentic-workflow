namespace Aw.Sindri.Contracts.Resources.Http;

/// <summary>Delete an owner's resources ('sindri resources purge &lt;owner&gt;'; POST /sindri/resources/purge; MCP resources_purge).</summary>
/// <param name="Owner">The owner as 'workflow:&lt;slug&gt;', 'node:&lt;slug&gt;/&lt;id&gt;' or 'toolkit:&lt;name&gt;'.</param>
public sealed record PurgeResourcesRequest(string Owner);
