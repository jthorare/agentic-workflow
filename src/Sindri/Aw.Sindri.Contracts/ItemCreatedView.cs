using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts;

/// <summary>POST /sindri/items' answer (API spec §3.2 ItemCreated, P3): the accepted command and the new item's id.</summary>
/// <param name="Accepted">The accepted command (its sequence is the next query's X-Sindri-After).</param>
/// <param name="ItemId">The new item's id.</param>
/// <param name="Warning">An optional warning when a follow-up link could not be written.</param>
public sealed record ItemCreatedView(
    CommandAcceptedView Accepted,
    string ItemId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Warning = null);
