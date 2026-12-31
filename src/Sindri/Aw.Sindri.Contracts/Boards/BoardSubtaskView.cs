namespace Aw.Sindri.Contracts.Boards;

/// <summary>One subtask of a card's issue.</summary>
/// <param name="IssueKey">Its key.</param>
/// <param name="Title">Its title.</param>
/// <param name="StateType">Linear's state type.</param>
/// <param name="State">Linear's word for the state.</param>
/// <param name="Board">The other board that holds it; null when it is on this one or on none.</param>
public sealed record BoardSubtaskView(string IssueKey, string Title, string? StateType = null, string? State = null, string? Board = null)
{
    /// <inheritdoc />
    public override string ToString() => "BoardSubtaskView(hidden)";
}
