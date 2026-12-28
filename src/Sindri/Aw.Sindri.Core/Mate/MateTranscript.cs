namespace Aw.Sindri.Core.Mate;

/// <summary>A part of the Mate's conversation, oldest first.</summary>
/// <param name="Lines">What was said.</param>
/// <param name="Earlier">True when lines between the asked place (or the start) and the first one here are left out.</param>
/// <param name="More">True when newer lines follow the last one here.</param>
public sealed record MateTranscript(IReadOnlyList<MateLine> Lines, bool Earlier, bool More)
{
    /// <summary>The place to ask older lines before; only when there is more before it, on an answer of older lines or one without lines.</summary>
    public long? Before { get; init; }

    /// <summary>The agent whose transcript the lines come from, or null when nobody says.</summary>
    public string? Provider { get; init; }
}
