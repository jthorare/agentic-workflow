using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Takes the word of a card's own agent on the skill its column sent to it.</summary>
internal sealed class FinishColumnSkillService(BoardBindings store, IBoardCards cards, ICardColumnEntry columns, ICardWakes wakes, ICardAutomationGate gate, CardCallerAgent agent, ITextScrubber scrubber)
    : IService<FinishColumnSkillRequest, FinishColumnSkillResponse>
{
    private const int NoteMax = 500;

    public async ValueTask<Result<FinishColumnSkillResponse>> Handle(FinishColumnSkillRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var caller = await agent.Read(cancellationToken).ConfigureAwait(false);
        if (caller.IsError)
        {
            return caller.Error;
        }

        var card = await Told(caller.Value, cancellationToken).ConfigureAwait(false);
        return card.IsError
            ? card.Error
            : await gate.Owner(card.Value, ct => Record(card.Value, caller.Value.Launch, request, ct), cancellationToken).ConfigureAwait(false);
    }

    // why: the card is the one whose column line went to this agent's conversation, so no argument names a card
    private async ValueTask<Result<BoardCardId>> Told(CardCallerAgent.Caller caller, CancellationToken cancellationToken)
    {
        var rows = await store.Views.List<BoardCardRow>(ViewNames.BoardCards, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        foreach (var row in rows.Value.Where(static r => r is { Archived: false, ColumnRun: not null }))
        {
            // why: the filter keeps only rows with a column run
            var line = await wakes.Find(row.ColumnRun!.Request, cancellationToken).ConfigureAwait(false);
            if (line.IsError)
            {
                return line.Error;
            }

            if (line.Value is { } wake && (wake.NotEntered || wake.State is not (CardWakeState.Waiting or CardWakeState.Cancelled)) && wake.Launch is { } sent && caller.SpeaksFor(sent))
            {
                return row.Id;
            }
        }

        return SindriErrors.InvalidInput.With("no column skill was sent to this agent; nothing changed");
    }

    private async ValueTask<Result<FinishColumnSkillResponse>> Record(BoardCardId id, string launch, FinishColumnSkillRequest request, CancellationToken cancellationToken)
    {
        var read = await cards.Get(id, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { Card.ColumnRun: { } run } card)
        {
            return read.IsError ? read.Error : SindriErrors.CardNotFound.With($"No card {id.Value}");
        }

        var entry = await columns.Current(card, cancellationToken).ConfigureAwait(false);
        if (entry.IsError)
        {
            return entry.Error;
        }

        var finished = (run with { Launch = launch }).Finish(request.Skill.TrimStart('/'), request.Outcome, launch, entry.Value.Entry);
        return finished.IsError ? finished.Error : await Append(id, finished.Value, card.Card.AutoMove?.At, request.Note, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<FinishColumnSkillResponse>> Append(BoardCardId card, ColumnSequence run, DateTimeOffset? shown, string? note, CancellationToken cancellationToken)
    {
        if (store.Held.Current is not { } grant)
        {
            return BoardBindings.NotRunning();
        }

        var said = note is null ? null : scrubber.Scrub(note);
        said = said?.Length > NoteMax ? said[..NoteMax] : said;
        var reported = new BoardColumnReported(card, run.Entry, run.Position, run.Reported.GetValueOrDefault(), said);
        var entry = store.Events.Entry(EventTypes.BoardColumnReported, reported, string.Create(CultureInfo.InvariantCulture, $"board.column.reported:{card.Value}:{run.Entry}:{run.Position}:{run.Reported}:{shown?.UtcTicks}"));
        var appended = await store.Ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : new FinishColumnSkillResponse(card.Value, run.Line());
    }
}
