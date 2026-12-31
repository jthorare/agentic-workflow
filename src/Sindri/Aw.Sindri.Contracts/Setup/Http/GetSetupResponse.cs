using Aw.Sindri.Contracts.Home.Http;
using Aw.Sindri.Contracts.Workflows.Http;

namespace Aw.Sindri.Contracts.Setup.Http;

/// <summary>The setup list.</summary>
/// <param name="Steps">The five steps in their fixed order: repo, profile, mcp, map, sources.</param>
/// <param name="AsOf">How fresh the views are (API spec §2.2).</param>
public sealed record GetSetupResponse(IReadOnlyList<SetupStep> Steps, AsOf AsOf);
