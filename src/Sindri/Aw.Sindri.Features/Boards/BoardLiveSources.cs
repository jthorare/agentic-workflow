using Aw.Kernel.Registration;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Boards;

/// <summary>What the board reads about the live sessions on this computer.</summary>
/// <param name="Fleet">The fleet hook's state files.</param>
/// <param name="Sessions">The collected sessions.</param>
/// <param name="Origins">Where each profile repo was cloned from; null matches repos by name only.</param>
/// <param name="Ended">Says which cards' agents ended and can be resumed; null marks none.</param>
/// <param name="Forge">The effective forge configuration; null names no skipped repo.</param>
/// <param name="Files">The launches' marker files, which say whether an agent works when a scan could not; null asks none.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed record BoardLiveSources(
    IFleetStates Fleet, ISessionSnapshot Sessions, IRepoOrigins? Origins = null, CardEndedAgents? Ended = null,
    EffectiveForge? Forge = null, ILaunchSignals? Files = null);
