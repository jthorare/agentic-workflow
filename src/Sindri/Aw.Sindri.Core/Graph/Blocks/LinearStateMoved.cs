namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>What <see cref="ILinearStatePort"/> did.</summary>
/// <param name="Issue">The issue's key ('ENG-12').</param>
/// <param name="State">The state's name as Linear spells it.</param>
/// <param name="Moved">False when the issue was already in the state, so nothing was sent.</param>
/// <param name="SeenState">Linear's id of the state the step last saw the issue in: the new state. A re-run of the step compares Linear with it.</param>
public sealed record LinearStateMoved(string Issue, string State, bool Moved, string SeenState)
{
    /// <summary>The step's output field, and the member of a port's error, that holds the issue's key.</summary>
    public const string IssueField = "issueKey";

    /// <summary>The step's output field, and the member of a port's error, that holds <see cref="SeenState"/>.</summary>
    public const string SeenField = "seenStateId";
}
