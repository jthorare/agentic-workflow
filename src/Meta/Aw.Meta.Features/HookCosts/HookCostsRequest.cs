namespace Aw.Meta.Features.HookCosts;

/// <summary>The HookCosts request: which records to report on.</summary>
/// <param name="Session">Only this session's file (its name without .jsonl, or _nosid); null for every session.</param>
/// <param name="Since">Only records this recent; null for everything kept.</param>
/// <param name="Top">Only the rows with the most wall time; null for every row.</param>
public sealed record HookCostsRequest(string? Session = null, TimeSpan? Since = null, int? Top = null);
