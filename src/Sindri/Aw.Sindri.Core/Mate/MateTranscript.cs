namespace Aw.Sindri.Core.Mate;

/// <summary>A part of the Mate's conversation, oldest first.</summary>
/// <param name="Lines">What was said.</param>
/// <param name="Earlier">True when lines between the asked place (or the start) and the first one here are left out.</param>
/// <param name="More">True when newer lines follow the last one here.</param>
public sealed record MateTranscript(IReadOnlyList<MateLine> Lines, bool Earlier, bool More);
