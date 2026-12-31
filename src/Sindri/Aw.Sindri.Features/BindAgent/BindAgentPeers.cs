using Aw.Kernel.Registration;
using Aw.Sindri.Core.Launches;

namespace Aw.Sindri.Features.BindAgent;

/// <summary>Groups the session-resolution and card-resolution collaborators of <see cref="BindAgentService"/>.</summary>
/// <param name="Launches">Finds a launched session's id.</param>
/// <param name="Blocks">Finds a hand-started session by REX_BLOCK.</param>
/// <param name="Cards">Resolves or auto-creates a board card when binding by issue key.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed record BindAgentPeers(ILaunchViews Launches, RexBlockSessions Blocks, BindAgentCardResolver? Cards = null);
