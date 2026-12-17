using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.GetReviewReadiness;

/// <summary>The one readiness decision for a pull request (issue 5222, PR 2): read-only toward the forge.</summary>
/// <param name="Link">The pull request's link.</param>
public sealed record GetReviewReadinessRequest(string Link) : IQuery<GetReviewReadinessResponse>;
