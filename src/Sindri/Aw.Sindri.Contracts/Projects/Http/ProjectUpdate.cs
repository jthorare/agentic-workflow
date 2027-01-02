using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Projects.Http;

/// <summary>One Linear project update the owned index keeps (issue 5041): what a project's page lists, newest first.</summary>
/// <param name="Key">Linear's id of the update (written as "id").</param>
/// <param name="Health">'onTrack', 'atRisk' or 'offTrack', as Linear writes it.</param>
/// <param name="Body">The update's text as markdown.</param>
/// <param name="AuthorRef">Who posted it, as 'linear:user/&lt;id&gt;' (the form ‘ProjectPerson.Ref’ uses; written as "authorId").</param>
/// <param name="CreatedAt">When Linear created it.</param>
public sealed record ProjectUpdate(
    [property: JsonPropertyName("id")] string Key,
    string Health,
    string Body,
    [property: JsonPropertyName("authorId")] string AuthorRef,
    DateTimeOffset CreatedAt)
{
    /// <inheritdoc />
    public override string ToString() => "ProjectUpdate(hidden)";
}
