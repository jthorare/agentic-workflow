using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>A card's lead: "you" for a led project, else the lead's name (from Linear: untrusted).</summary>
/// <param name="You">Whether the owner leads it.</param>
/// <param name="Name">The lead's name when it isn't the owner, else null.</param>
/// <param name="Uuid">The lead's Linear id, also when the owner leads it; null when Sindri stores none. Names repeat, so a comparison with Linear's lead uses this.</param>
public sealed record ProjectLead(bool You, string? Name, [property: JsonPropertyName("id")] string? Uuid = null);
