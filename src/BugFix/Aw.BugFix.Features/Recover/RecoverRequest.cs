using Aw.BugFix.Core.Ids;

namespace Aw.BugFix.Features.Recover;

/// <summary>The recover: prove a recorded candidate again when the frozen test environment is gone, in a new state directory.</summary>
/// <param name="StateDirectory">The new state directory.</param>
/// <param name="From">The bug fix whose environment is gone; only read.</param>
/// <param name="Candidate">The candidate to prove.</param>
/// <param name="BaselineDirectory">A clean checkout at the baseline commit (the red).</param>
/// <param name="WorkingDirectory">A clean checkout at the candidate's commit.</param>
public sealed record RecoverRequest(
    string StateDirectory,
    string From,
    CandidateId Candidate,
    string BaselineDirectory,
    string WorkingDirectory);
