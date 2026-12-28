namespace Aw.Sindri.Core.Boards;

/// <summary>One reason a merge was refused. The 409 answer of POST /sindri/board-cards/merge lists every one that holds, as 'reasons'.</summary>
/// <param name="Code">The SND code, 'SND-MERGE-001' to 'SND-MERGE-004' or 'SND-BOARD-003'.</param>
/// <param name="Reason">A plain sentence.</param>
/// <param name="Details">The review's own reasons, one sentence each, or null.</param>
public sealed record MergeReason(string Code, string Reason, IReadOnlyList<string>? Details = null);
