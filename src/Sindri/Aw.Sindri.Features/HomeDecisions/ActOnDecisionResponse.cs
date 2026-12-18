using Aw.Sindri.Core.HomeReads;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.HomeDecisions;

/// <summary>What the act did.</summary>
/// <param name="Id">The decision's row.</param>
/// <param name="Action">The action.</param>
/// <param name="Effect">What it did, naming the exact target.</param>
/// <param name="Target">What it went to.</param>
/// <param name="Answer">The answer the run took, or null when the act sent none.</param>
/// <param name="Until">When a deferred decision comes back, or null.</param>
internal sealed record ActOnDecisionResponse(HomeRowId Id, string Action, string Effect, HomeAskTarget Target, string? Answer, DateTimeOffset? Until);
