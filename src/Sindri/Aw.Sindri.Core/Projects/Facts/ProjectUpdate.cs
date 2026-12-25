using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Projects.Facts;

/// <summary>One Linear project update the owned index keeps (issue 5041): what a project's page lists, newest first.</summary>
/// <param name="Key">Linear's id of the update (written as "id").</param>
/// <param name="Health">The health text Linear sent (it names 'onTrack', 'atRisk' and 'offTrack'; ingest keeps any non-empty value and checks none), so it goes to sessions unfenced on that assumption (FencePlan).</param>
/// <param name="Body">The update's text as markdown.</param>
/// <param name="AuthorRef">Who posted it, as 'linear:user/&lt;id&gt;' (the form <see cref="ProjectPerson.Ref"/> uses; written as "authorId").</param>
/// <param name="CreatedAt">When Linear created it.</param>
public sealed record ProjectUpdate([property: JsonPropertyName("id")] string Key, string Health, string Body, [property: JsonPropertyName("authorId")] string AuthorRef, DateTimeOffset CreatedAt);
