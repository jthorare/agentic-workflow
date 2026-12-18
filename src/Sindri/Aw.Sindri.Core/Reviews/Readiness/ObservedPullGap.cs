namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>One reason a reading is incomplete.</summary>
/// <param name="Kind">The forge's gap kind (PageLimit, TargetMoved ...).</param>
/// <param name="Source">The read it happened in.</param>
/// <param name="Detail">A short explanation.</param>
public sealed record ObservedPullGap(string Kind, string Source, string Detail);
