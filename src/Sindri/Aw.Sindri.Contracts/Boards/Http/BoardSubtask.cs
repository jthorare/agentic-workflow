using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>One subtask of a card's issue.</summary>
/// <param name="IssueKey">Its key.</param>
/// <param name="Title">Its title.</param>
/// <param name="StateType">Linear's state type; null when unknown.</param>
/// <param name="State">Linear's word for the state.</param>
/// <param name="Board">The name of the other board that holds its card; null when it is on this board or on none.</param>
public sealed record BoardSubtask(
    string IssueKey,
    string Title,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? StateType,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? State,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Board = null)
{
    /// <inheritdoc />
    public override string ToString() => "BoardSubtask(hidden)";
}
