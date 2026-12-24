using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Aw.Context.Core.Linear;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>
/// A project as Linear answered a write (#4980) or the live read (#5489). The owner's name and description are Linear's own text, which the ingest clean never saw. An agent session never gets that text: <see cref="ForSession"/> gives it a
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
/// <param name="NameSha256">For a session, <see cref="Hash"/> of Linear's own name; it sends this back as the opened value. Left out for the owner.</param>
/// <param name="DescriptionSha256">The same for the description.</param>
internal sealed record LinearProjectWriteView(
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
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DescriptionSha256 = null)
{
    /// <summary>What a project key starts with.</summary>
    internal const string KeyPrefix = "linear:project/";

    /// <summary>The view of one of Context's projects.</summary>
    /// <param name="project">The project as Linear has it.</param>
    /// <returns>The view.</returns>
    internal static LinearProjectWriteView Of(LinearProjectView project)
    {
        ArgumentNullException.ThrowIfNull(project);
        return new LinearProjectWriteView(
            KeyPrefix + project.Id.Value, project.Name, project.Description ?? string.Empty, project.Url, project.State, project.LeadId?.Value, project.StartDate, project.TargetDate, project.TeamKeys, project.UpdatedAt);
    }

    /// <summary>This project of Linear's as <paramref name="callers"/>' current caller may see it: a session's view for an agent session, unchanged for anyone else.</summary>
    /// <param name="callers">The current caller.</param>
    /// <returns>The view.</returns>
    internal LinearProjectWriteView For(ICallerContextAccessor callers) => callers.Current?.Class == CallerClass.Session ? ForSession() : this;

    /// <summary>The hash a session gets in place of a text: lowercase hex SHA-256 of its UTF-8 bytes.</summary>
    /// <param name="text">Linear's own text.</param>
    /// <returns>The hash.</returns>
    internal static string Hash(string? text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text ?? string.Empty)));

    /// <summary>This project of Linear's as an agent session may see it: hashes of the name and the description, and as their text only <paramref name="cleaned"/>'s, when one is given.</summary>
    /// <param name="cleaned">The same project through the ingest clean, or null to give no text.</param>
    /// <returns>The session's view.</returns>
    internal LinearProjectWriteView ForSession(LinearProjectWriteView? cleaned = null) =>
        this with { Name = cleaned?.Name, Description = cleaned?.Description, Url = null, NameSha256 = Hash(Name), DescriptionSha256 = Hash(Description) };
}
