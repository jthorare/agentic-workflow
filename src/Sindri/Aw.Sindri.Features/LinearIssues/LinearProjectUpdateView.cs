namespace Aw.Sindri.Features.LinearIssues;

/// <summary>A status update as Linear answered it.</summary>
/// <param name="Id">The update's Linear id.</param>
/// <param name="Health">'onTrack', 'atRisk' or 'offTrack'.</param>
/// <param name="Body">The text.</param>
/// <param name="AuthorId">The author's Linear user id.</param>
/// <param name="CreatedAt">When it was posted.</param>
internal sealed record LinearProjectUpdateView(string Id, string Health, string Body, string AuthorId, DateTimeOffset CreatedAt);
