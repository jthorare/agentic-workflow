namespace Aw.Sindri.Features.Mate;

/// <summary>When this process last started the Mate, so a look does not read a collector pass from before that start as the new session (issue 5966).</summary>
internal sealed class MateStarts
{
    /// <summary>The end of the last start, or null when none ran here.</summary>
    internal DateTimeOffset? Last { get; set; }
}
