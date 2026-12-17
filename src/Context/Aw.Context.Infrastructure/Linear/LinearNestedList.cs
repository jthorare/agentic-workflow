namespace Aw.Context.Infrastructure.Linear;

/// <summary>A list inside a node (a team's members, an initiative's projects) whose first page came with the node.</summary>
/// <param name="Operation">The operation that reads the node's next page of it, from '$id' and '$after' ('TeamMembers').</param>
/// <param name="Id">The node's Linear id.</param>
/// <param name="First">The page that came with the node; null when Linear sent none.</param>
/// <param name="Pick">Takes the next page out of the operation's data.</param>
/// <typeparam name="TData">The operation's data record.</typeparam>
/// <typeparam name="TNode">The node record of the list.</typeparam>
internal sealed record LinearNestedList<TData, TNode>(string Operation, string Id, LinearConnection<TNode>? First, Func<TData, LinearConnection<TNode>?> Pick);
