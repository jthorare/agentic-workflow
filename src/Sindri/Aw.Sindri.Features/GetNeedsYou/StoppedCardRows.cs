using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.OpenTargets;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.GetNeedsYou;

/// <summary>The rows of the cards that stay in their column until a person acts: the agent's word leads to no column, or the card went round as often as it may.</summary>
internal static class StoppedCardRows
{
    private const int TitleMax = 120;
    private const int ReasonMax = 300;

    /// <summary>Reads the rows.</summary>
    /// <param name="views">The boards and cards.</param>
    /// <param name="scrubber">Scrubs the text.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>One row per card; empty when the views can't be read.</returns>
    public static async ValueTask<IReadOnlyList<NeedsYouRow>> Read(IViewReader views, ITextScrubber scrubber, CancellationToken cancellationToken)
    {
        var boards = await views.List<BoardRow>(ViewNames.Boards, cancellationToken).ConfigureAwait(false);
        var cards = boards.IsError ? boards.Error : await views.List<BoardCardRow>(ViewNames.BoardCards, cancellationToken).ConfigureAwait(false);
        if (cards.IsError)
        {
            return [];
        }

        var open = boards.Value.Where(static b => !b.Archived).ToDictionary(static b => b.Id);
        return [.. cards.Value
            .Select(c => c is { Archived: false, Removed: false, HandsOff: false } && open.TryGetValue(c.Board, out var board) && board.Shows(c.Id) ? Of(c, board, scrubber) : null)
            .OfType<NeedsYouRow>()];
    }

    private static NeedsYouRow? Of(BoardCardRow card, BoardRow board, ITextScrubber scrubber)
    {
        if (card.AutoMove is not { Reason: BoardAutoMoveReasons.OutcomeStays or BoardAutoMoveReasons.ChainStopped } stopped
            || CliForm.Parse("sindri board card agent <card>").Bind(form => form.Fill("card", card.Id)) is not { IsSuccess: true } cli)
        {
            return null;
        }

        var repo = board.Repo is { } name && RepoName.TryFrom(name, out var parsed) ? parsed : (RepoName?)null;
        return new NeedsYouRow(
            NeedsYouRowIds.AgentAsks(card.Id),   // why: one row per card, and the row of an agent that asks now stands in its place
            NeedsYouKind.AgentAsks,
            SafeText.Clean(scrubber, "card · waits for you to move it on", TitleMax),
            new NeedsYouSubject(SubjectKind.Card, SubjectId.From(card.Id.Value)),
            Item: null,
            SafeText.Clean(scrubber, card.Title, TitleMax),
            SafeText.Clean(scrubber, stopped.Text, ReasonMax),
            repo,
            Urgency.Colour,
            stopped.At,
            RecordedOnly: false,
            Notice: null,
            AnswerKind: null,
            PrimaryAction: null,
            [],
            cli.Value.Text,
            new NeedsYouOpen(NeedsYouRoutes.Card(card.Board, card.Id), "Open the card"));
    }
}
