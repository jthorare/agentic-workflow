using Aw.Sindri.Contracts.Ids;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>
/// What an '{itemId}' route segment or an '?item=' value holds (API spec §3.1): the item's id, or a tracker alias it is
/// linked under. Exactly one of the two is set; the item resolver turns either into the item. Written as its text.
/// </summary>
/// <param name="Id">The item id, when the text is one.</param>
/// <param name="Alias">The alias, when the text is one.</param>
public readonly record struct ItemRef(ItemId? Id, ItemAlias? Alias);
