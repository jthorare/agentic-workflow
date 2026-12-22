using Aw.Kernel;

namespace Aw.Sindri.Features.PollConnections;

/// <summary>The groups one round polls.</summary>
/// <param name="Groups">The workflow triggers' groups, and the observation groups.</param>
/// <param name="Unobserved">Why the observation groups could not be built, or null. The triggers' groups are polled either way.</param>
internal sealed record CollectedGroups(IReadOnlyList<PollGroup> Groups, Error? Unobserved = null);
