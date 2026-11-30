using Aw.Meta.Core.Events;

namespace Aw.Meta.Features.ProblemSync;

/// <summary>What the retry guard's state file says now.</summary>
/// <param name="Problems">The open problems, one per key, ordered by key.</param>
/// <param name="Overrides">The overrides the file still holds, oldest first.</param>
internal sealed record GuardSnapshot(IReadOnlyList<ProblemFacts> Problems, IReadOnlyList<OverrideFacts> Overrides);
