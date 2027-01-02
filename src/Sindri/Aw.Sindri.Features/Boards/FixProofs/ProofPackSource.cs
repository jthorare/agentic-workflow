using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>Where a pack came from.</summary>
/// <param name="Run">The run's name; the proof's source is 'sindri:' and this.</param>
/// <param name="Reason">What the proof rests on, in one sentence.</param>
/// <param name="Pictures">The before and after pictures, or null for none.</param>
internal sealed record ProofPackSource(string Run, string Reason, IReadOnlyDictionary<ProofSide, ReadOnlyMemory<byte>>? Pictures = null)
{
    /// <summary>The pictures of single screens, by side and screen name.</summary>
    internal IReadOnlyDictionary<(ProofSide Side, string Key), ReadOnlyMemory<byte>>? Visuals { get; init; }
}
