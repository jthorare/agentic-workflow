using Aw.BugFix.Core.Ids;

namespace Aw.BugFix.Features.Recover;

/// <summary>The result of recover.</summary>
/// <param name="State">The new state directory: every later command takes it.</param>
/// <param name="Candidate">The candidate, now with a passing run and no verdict.</param>
/// <param name="Changed">The names of what differs from the old baseline: variables, and "program". Never a value.</param>
/// <param name="Red">The new failing baseline run.</param>
/// <param name="Green">The candidate's passing run.</param>
/// <param name="Next">What to do next.</param>
public sealed record RecoverResponse(
    string State,
    CandidateId Candidate,
    IReadOnlyList<string> Changed,
    string Red,
    string Green,
    string Next);
