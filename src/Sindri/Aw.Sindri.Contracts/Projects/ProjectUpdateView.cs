namespace Aw.Sindri.Contracts.Projects;

/// <summary>One Linear project update on GET /sindri/projects/{id} (issue 5041).</summary>
/// <param name="Id">Linear's id of the update.</param>
/// <param name="Health">"onTrack", "atRisk" or "offTrack", as Linear writes it.</param>
/// <param name="Body">The update's text as markdown.</param>
/// <param name="AuthorId">Who posted it, as "linear:user/&lt;id&gt;".</param>
/// <param name="CreatedAt">When Linear created it.</param>
public sealed record ProjectUpdateView(string Id, string Health, string Body, string AuthorId, DateTimeOffset CreatedAt);
