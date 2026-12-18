namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>
/// The frozen brief a pull request is measured against (issue 5222, positions 07 and 08): the scope packet's effective
/// digest and amendment digest, the digest of the latest owner-approved source, and the active requirements in order.
/// </summary>
/// <param name="ScopeDigest">The frozen brief's effective digest (the original with every approved amendment applied).</param>
/// <param name="AmendmentDigest">The digest of the approved amendments.</param>
/// <param name="ApprovedSourceDigest">The effective digest of the latest owner-approved source; differs from <paramref name="ScopeDigest"/> when the tracker moved on.</param>
/// <param name="Requirements">The active requirements, in the brief's order.</param>
public sealed record ProjectBrief(string ScopeDigest, string AmendmentDigest, string ApprovedSourceDigest, IReadOnlyList<BriefRequirement> Requirements);
