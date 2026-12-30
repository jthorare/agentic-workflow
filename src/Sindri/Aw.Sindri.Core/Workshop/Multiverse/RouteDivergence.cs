namespace Aw.Sindri.Core.Workshop.Multiverse;

/// <summary>Per-route request count or HTTP status difference between the Master Driver world and a candidate world.</summary>
/// <param name="RouteKey">Normalized route key such as POST /api/orders.</param>
/// <param name="MasterCount">Observed request count in the Master Driver world.</param>
/// <param name="CandidateCount">Observed request count in the candidate world.</param>
/// <param name="MasterStatus">Observed HTTP status in the Master Driver world (0 when unobserved).</param>
/// <param name="CandidateStatus">Observed HTTP status in the candidate world (0 when unobserved).</param>
public sealed record RouteDivergence(
    string RouteKey,
    int MasterCount,
    int CandidateCount,
    int MasterStatus = 0,
    int CandidateStatus = 0);
