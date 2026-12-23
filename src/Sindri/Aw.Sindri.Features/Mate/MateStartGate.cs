namespace Aw.Sindri.Features.Mate;

/// <summary>One start of the Mate at a time for the whole process (issue 5966): the owner's restart, the start after a control plane restart and the look that records an ended Mate never overlap.</summary>
internal static class MateStartGate
{
    /// <summary>Held for the length of one start, recovery or look.</summary>
    internal static SemaphoreSlim One { get; } = new(1, 1);
}
