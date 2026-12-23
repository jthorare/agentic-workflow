using Aw.Kernel;
using Aw.Sindri.Core.Connections;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.PollConnections;

/// <summary>The groups one round polls.</summary>
/// <param name="Groups">The workflow triggers' groups, and the observation groups.</param>
/// <param name="Unobserved">Why the observation groups could not be built, or null. The triggers' groups are polled either way.</param>
/// <param name="Away">The GitHub connections that are not connected now: they observe nothing this round, and their observation cursors keep their place.</param>
internal sealed record CollectedGroups(IReadOnlyList<PollGroup> Groups, Error? Unobserved = null, IReadOnlySet<ConnectionName>? Away = null);
