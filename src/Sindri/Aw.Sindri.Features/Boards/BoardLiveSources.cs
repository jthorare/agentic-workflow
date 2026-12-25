using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Boards;

/// <summary>What the board reads about the live sessions on this computer.</summary>
/// <param name="Fleet">The fleet hook's state files.</param>
/// <param name="Sessions">The collected sessions.</param>
/// <param name="Origins">Where each profile repo was cloned from; null matches repos by name only.</param>
/// <param name="ProjectGroups">Groups board cards under stored Linear projects; null skips grouping.</param>
internal sealed record BoardLiveSources(IFleetStates Fleet, ISessionSnapshot Sessions, IRepoOrigins? Origins = null, BoardProjectGroupsReader? ProjectGroups = null);
