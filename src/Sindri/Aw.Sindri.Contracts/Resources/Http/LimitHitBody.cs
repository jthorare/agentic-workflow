using Aw.Sindri.Contracts.Home.Http;

namespace Aw.Sindri.Contracts.Resources.Http;

/// <summary>The body of POST /sindri/launches/{launchId}/limit-hit: '{kind, peak}'; the launch comes from the route and the proof from X-Sindri-Launch-Secret.</summary>
/// <param name="Kind">Which limit was reached.</param>
/// <param name="Peak">The peak: a count for pids, bytes for memory and disk.</param>
public sealed record LimitHitBody(LimitHitKind Kind, long Peak);
