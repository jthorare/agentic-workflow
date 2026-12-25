using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Linear;

namespace Aw.Sindri.Features.GetLinearWorkspaceLookups;

/// <summary>'GET /sindri/linear/lookups' (issue 5257): what the Linear filters offer for every picked team at once, with the projects and initiatives. Owner only.</summary>
internal sealed record GetLinearWorkspaceLookupsRequest : IQuery<LinearWorkspaceLookupsResponse>;
