using Aw.Kernel;

namespace Aw.Sindri.Core.Graph.Blocks;

/// <summary>Where a 'linear_move_state' node moves an issue: the Linear write path the app's issue sheet uses, behind the card's automation gate (boards spec REQ-9, REQ-10).</summary>
public interface ILinearStatePort
{
    /// <summary>Moves the Linear issue of the run's card to a state of the issue's team. An issue already in the state is left alone.</summary>
    /// <param name="move">The run, the node and the state's name.</param>
    /// <param name="cancellationToken">Cancels the move.</param>
    /// <returns>
    /// What happened. SND-GRAPH-102 when the run is bound to no card, the card has no Linear issue, the team has no such state, or the issue's state changed in Linear since the step last saw it;
    /// SND-BOARD-003 when the card is hands-off; else the write's own error. Nothing was sent for any of the named codes. An error of a move that read the issue's state carries
    /// <see cref="LinearStateMoved.IssueField"/> and <see cref="LinearStateMoved.SeenField"/>.
    /// </returns>
    public ValueTask<Result<LinearStateMoved>> Move(LinearStateMove move, CancellationToken cancellationToken);
}
