using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <content>What a sync works on and what it counts.</content>
internal sealed partial class BoardLinearProjectSync
{
    private static long? Max(long? a, long? b) => a is null ? b : b is null ? a : Math.Max(a.Value, b.Value);

    private sealed record IssueText(string? Title, string? Identifier, string Fallback);

    private sealed record SyncTarget(BoardRow Board, string CanonicalProjectKey, Dictionary<BoardCardId, BoardCardRow> Existing, string? Workspace);

    private sealed record IssueOutcome(OutcomeKind Kind, long? Sequence)
    {
        internal static IssueOutcome Add(long? seq) => new(OutcomeKind.Added, seq);

        internal static IssueOutcome Update(long? seq) => new(OutcomeKind.Updated, seq);

        internal static IssueOutcome Skip() => new(OutcomeKind.Skipped, Sequence: null);
    }

    private enum OutcomeKind { Added, Updated, Skipped }

    private sealed class Counts
    {
        internal int Added { get; private set; }

        internal int Updated { get; private set; }

        internal int Skipped { get; private set; }

        internal long? MaxSequence { get; private set; }

        internal void Record(IssueOutcome outcome)
        {
            switch (outcome.Kind)
            {
                case OutcomeKind.Added: Added++; break;
                case OutcomeKind.Updated: Updated++; break;
                case OutcomeKind.Skipped:
                default: Skipped++; break;
            }

            MaxSequence = Max(MaxSequence, outcome.Sequence);
        }
    }
}
