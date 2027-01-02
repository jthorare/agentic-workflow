namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The body of POST /sindri/items/{itemId}/close: '{reason, itemVersion}'; the item comes from the route.</summary>
/// <param name="Reason">'done' or 'cancelled'.</param>
/// <param name="ItemVersion">The version the human saw (required: a missing one is a 400).</param>
public sealed record CloseItemBody(CloseReason Reason, long ItemVersion);
