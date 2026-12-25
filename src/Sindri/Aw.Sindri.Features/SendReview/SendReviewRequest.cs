using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.SendReview;

/// <summary>Send a review of a PR to GitHub (POST /sindri/reviews/{owner}/{repo}/{number}/review; issue 3099): the verdict, the text and the line comments in one review.</summary>
/// <param name="Owner">The PR's repository owner.</param>
/// <param name="Repo">The PR's repository name.</param>
/// <param name="Number">The PR number.</param>
/// <param name="Verdict">approve, request-changes or comment.</param>
/// <param name="Head">The head sha on the screen: 40 hex digits. A PR that moved on gets nothing.</param>
/// <param name="Send">One GUID per review: keep it until an answer of sent, already-sent, moved or line-refused arrives, and send the same one after an error. Sending it again posts nothing, so text edited before such a repeat isn't posted when the answer is already-sent.</param>
/// <param name="Body">The review's text; null for none.</param>
/// <param name="Comments">The line comments; null for none.</param>
public sealed record SendReviewRequest(string Owner, string Repo, int Number, string Verdict, string Head, string Send, string? Body, IReadOnlyList<SendReviewComment>? Comments)
    : ICommand<SendReviewResponse>;
