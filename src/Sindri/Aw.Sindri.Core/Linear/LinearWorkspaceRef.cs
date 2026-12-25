namespace Aw.Sindri.Core.Linear;

/// <summary>The Linear workspace the filter choices are from. Another key means another workspace, so no earlier pick holds.</summary>
/// <param name="UrlKey">The workspace's url key, 'acme' in linear.app/acme.</param>
public sealed record LinearWorkspaceRef(string UrlKey);
