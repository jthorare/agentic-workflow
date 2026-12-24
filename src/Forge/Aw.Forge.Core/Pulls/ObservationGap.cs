namespace Aw.Forge.Core.Pulls;

/// <summary>One reason a reading is incomplete.</summary>
/// <param name="Kind">What went wrong.</param>
/// <param name="Source">Which read it happened in (threads, inline-comments, reviews, comments, check-runs, statuses, policy, target).</param>
/// <param name="Detail">A short plain explanation; never forge text.</param>
public sealed record ObservationGap(ObservationGapKind Kind, string Source, string Detail);
