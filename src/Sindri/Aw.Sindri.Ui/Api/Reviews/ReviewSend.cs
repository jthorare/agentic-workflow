namespace Aw.Sindri.Ui.Api.Reviews;

/// <summary>POST /sindri/reviews/{owner}/{repo}/{number}/review (issue 3099): one review of one PR.</summary>
/// <param name="Verdict">approve, request-changes or comment.</param>
/// <param name="Head">The head sha on the screen.</param>
/// <param name="Send">One GUID per review, kept until an answer arrives; the same one again posts nothing.</param>
/// <param name="Body">The review's text; null for none.</param>
/// <param name="Comments">The line comments.</param>
internal sealed record ReviewSend(string Verdict, string Head, string Send, string? Body, IReadOnlyList<ReviewCommentSend> Comments);
