using Aw.Context.Core.Sources;

namespace Aw.Context.Core.Linear;

/// <summary>A project update as the 'linear_project_update' table keeps it (migration 0038, boards spec D5).</summary>
/// <param name="Id">Linear's id of the update.</param>
/// <param name="ProjectId">Linear's id of the project it is on.</param>
/// <param name="Health">'onTrack', 'atRisk' or 'offTrack'.</param>
/// <param name="Body">The update's text as markdown.</param>
/// <param name="AuthorId">The author's Linear user id.</param>
/// <param name="CreatedAt">When Linear created it.</param>
public sealed record LinearProjectUpdateRow(ExternalId Id, ExternalId ProjectId, string Health, string Body, ExternalId AuthorId, DateTimeOffset CreatedAt);
