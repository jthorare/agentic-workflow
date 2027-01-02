namespace Aw.Sindri.Contracts.Setup.Http;

/// <summary>What <c lang="text">&lt;toolkit&gt; --manifest</c> prints (toolkit.json): name, version, resources and tools with their schemas.</summary>
/// <param name="Name">The toolkit name.</param>
/// <param name="Version">The toolkit version.</param>
/// <param name="Resources">The declared resources.</param>
/// <param name="Tools">The tools.</param>
public sealed record ToolkitManifest(string Name, string Version, IReadOnlyList<ToolkitResource> Resources, IReadOnlyList<ToolkitTool> Tools);
