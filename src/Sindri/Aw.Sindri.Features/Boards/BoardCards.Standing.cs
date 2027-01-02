using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;

namespace Aw.Sindri.Features.Boards;

/// <summary>A write that lands on a card another source made (<see cref="BoardCards"/>, continued; <see cref="BoardCardStanding"/>).</summary>
internal sealed partial class BoardCards
{
    // a card another source made (issue 5983): the add box keeps the text it finds there; a sync writes it and records that the card stands for the Linear issue too
    private async ValueTask<Result<BoardCardWritten?>> WriteStanding(UpsertStep step, BoardCardRow? card, CancellationToken cancellationToken)
    {
        var source = step.Upsert.Source;
        if (card is null || step.Id == BoardCardIds.For(step.Board.Id, source))
        {
            return await WriteUpsert(step, card, cancellationToken).ConfigureAwait(false);
        }

        if (source.Kind != BoardCardSource.Linear)
        {
            return new BoardCardWritten(card, Sequence: null, Changed: false);
        }

        var written = await WriteUnlessLeftAlone(step, card, cancellationToken).ConfigureAwait(false);
        if (written.IsError || written.Value is not { } done)
        {
            return written;
        }

        var target = BoardCardTarget.OfSource(source.Identity);
        var linked = await Record(new BoardCardLinking(card.Id, BoardCardLinkKind.Source, source.Identity), target, step.Grant, cancellationToken).ConfigureAwait(false);
        return linked.IsError ? linked.Error
            : linked.Value is { } sequence ? done with { Sequence = sequence, Changed = true }
            : done;
    }

    // why: a hands-off or archived card changes in nothing but the recorded id, so a later change of the key finds it
    private ValueTask<Result<BoardCardWritten?>> WriteUnlessLeftAlone(UpsertStep step, BoardCardRow card, CancellationToken cancellationToken) =>
        card is { HandsOff: true } or { Archived: true }
            ? ValueTask.FromResult(Results.Success<BoardCardWritten?>(new BoardCardWritten(card, Sequence: null, Changed: false)))
            : WriteUpsert(step, card, cancellationToken);
}
