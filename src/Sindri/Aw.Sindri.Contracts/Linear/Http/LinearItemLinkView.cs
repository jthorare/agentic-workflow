namespace Aw.Sindri.Contracts.Linear.Http;

/// <summary>The Sindri item working an issue.</summary>
/// <param name="Item">The item's id.</param>
/// <param name="ItemState">The item's state word ('running', 'done').</param>
public sealed record LinearItemLinkView(string Item, string ItemState);
