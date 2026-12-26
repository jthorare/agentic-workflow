using Aw.Sindri.Core.Graph.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>A pull request a card gets.</summary>
/// <param name="Pr">The pull request, 'owner/name#42'.</param>
/// <param name="Draft">Whether it is a draft.</param>
/// <param name="From">What found it, shown in the card's history.</param>
internal sealed record CardPull(string Pr, bool Draft, string From)
{
    /// <summary>How <see cref="From"/> starts when the card's branch found it.</summary>
    public const string OfBranch = "branch ";

    /// <summary>How the link's 'From' ends when the card had nowhere to go, so no pass owes it a move.</summary>
    public const string NoMove = ", no move needed";

    /// <summary>The run that opened it, or null.</summary>
    public WorkflowRunId? Run { get; init; }

    /// <summary>False when something else decides where the card goes, such as the column binding that started the run.</summary>
    public bool Moves { get; init; } = true;

    /// <summary>True for one that was opened too long ago to move a card by itself.</summary>
    public bool Old { get; init; }
}
