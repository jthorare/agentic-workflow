namespace Aw.Sindri.Features.Boards;

/// <summary>The finished review that lets a head merge.</summary>
/// <param name="How">'approved' or 'reviewed'.</param>
/// <param name="Reviewer">Who approved; null for a Sindri review.</param>
internal sealed record CardMergeReview(string How, string? Reviewer);
