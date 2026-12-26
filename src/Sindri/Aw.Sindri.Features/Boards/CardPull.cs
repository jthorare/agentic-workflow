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

    /// <summary>How <see cref="From"/> starts when the 'open_draft_pr' step opened it.</summary>
    public const string OfRun = "run ";

    /// <summary>Whether the 'From' of a link is one of Sindri's own.</summary>
    /// <param name="from">What made the link.</param>
    /// <returns>True for a link by the sweep or by the step.</returns>
    public static bool BySindri(string from) => from.StartsWith(OfBranch, StringComparison.Ordinal) || from.StartsWith(OfRun, StringComparison.Ordinal);

    /// <summary>The run that opened it, or null.</summary>
    public WorkflowRunId? Run { get; init; }

    /// <summary>False when something else decides where the card goes, such as the column binding that started the run.</summary>
    public bool Moves { get; init; } = true;

    /// <summary>True for one that was opened too long ago to move a card by itself.</summary>
    public bool Old { get; init; }
}
