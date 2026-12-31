namespace Aw.Sindri.Core.Events;

/// <summary>The 'review.submitted' audit payload: a person submitted a pull request review verdict. Key 'review.submitted:&lt;marker&gt;:&lt;outcome&gt;'; the envelope's actor is the caller.</summary>
/// <param name="Actor">Who submitted the review (human or remote device actor).</param>
/// <param name="Pull">The pull request, as 'owner/repo#number'.</param>
/// <param name="Verdict">The review verdict ('approve', 'request-changes', or 'comment').</param>
/// <param name="HeadSha">The pinned 40-character lowercase hex commit SHA.</param>
/// <param name="Outcome">How the forge answered ('posted', 'already-delivered', or 'unsure').</param>
public sealed record ReviewSubmitted(string Actor, string Pull, string Verdict, string HeadSha, string Outcome);
