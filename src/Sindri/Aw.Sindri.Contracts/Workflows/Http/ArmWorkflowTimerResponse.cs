namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>The stored timer.</summary>
/// <param name="TimerId">Its id.</param>
/// <param name="Node">The node it wakes.</param>
/// <param name="Item">The item's position, 0 outside a loop.</param>
/// <param name="FireAt">When it fires.</param>
/// <param name="State">Its state.</param>
public sealed record ArmWorkflowTimerResponse(string TimerId, string Node, int Item, DateTimeOffset FireAt, string State);
