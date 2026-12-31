using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Linear.Http;

/// <summary>
/// A project as Linear answered a write (#4980) or the live read (#5489). The owner's name and description are Linear's own text, which the ingest clean never saw. An agent session never gets that text: <c>ForSession</c> gives it a
/// SHA-256 of each instead (no url either, its slug is the name).
/// </summary>
/// <param name="Project">The project's key, 'linear:project/&lt;id&gt;', as the project verbs take it.</param>
/// <param name="Name">The name; null in a session's answer, except the cleaned copy in a 409.</param>
/// <param name="Description">The short summary; empty when it has none; null in a session's answer, except the cleaned copy in a 409.</param>
/// <param name="Url">The project's page in Linear, or null when Linear sent none.</param>
/// <param name="State">Linear's status type ('backlog', 'planned', 'started', 'paused', 'completed', 'canceled'), or null when Linear sent none.</param>
/// <param name="LeadId">The lead's Linear user id, or null for none.</param>
/// <param name="StartDate">The planned start, or null.</param>
/// <param name="TargetDate">The planned end, or null.</param>
/// <param name="Teams">The keys of the project's teams.</param>
/// <param name="UpdatedAt">When Linear last changed it.</param>
/// <param name="NameSha256">For a session, <c>Hash</c> of Linear's own name; it sends this back as the opened value. Left out for the owner.</param>
/// <param name="DescriptionSha256">The same for the description.</param>
public sealed record LinearProjectWriteView(
    string Project,
    string? Name,
    string? Description,
    string? Url,
    string? State,
    string? LeadId,
    DateOnly? StartDate,
    DateOnly? TargetDate,
    IReadOnlyList<string> Teams,
    DateTimeOffset UpdatedAt,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NameSha256 = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DescriptionSha256 = null);
