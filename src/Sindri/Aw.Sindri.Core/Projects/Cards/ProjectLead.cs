using System.Text.Json.Serialization;
using Aw.Sindri.Core.Projects.Facts;

namespace Aw.Sindri.Core.Projects.Cards;

/// <summary>A card's lead: "you" for a led project, else the lead's name (from Linear: untrusted).</summary>
/// <param name="You">Whether the owner leads it.</param>
/// <param name="Name">The lead's name when it isn't the owner, else null.</param>
/// <param name="Uuid">The lead's Linear id, also when the owner leads it; null when Sindri stores none. Names repeat, so a comparison with Linear's lead uses this.</param>
public sealed record ProjectLead(bool You, string? Name, [property: JsonPropertyName("id")] string? Uuid = null)
{
    private const string LinearUserPrefix = "linear:user/";

    /// <summary>The bare Linear id of a person, the form Linear's own lead id has.</summary>
    /// <param name="person">The person, whose ref is 'linear:user/&lt;id&gt;'; or null.</param>
    /// <returns>The id, or null when there is no person or the ref has no id.</returns>
    internal static string? IdOf(ProjectPerson? person) =>
        person?.Ref is { } reference && reference.StartsWith(LinearUserPrefix, StringComparison.Ordinal) && reference.Length > LinearUserPrefix.Length ? reference[LinearUserPrefix.Length..] : null;
}
