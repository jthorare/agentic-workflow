using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>The line a column's rule sends as the rule reads now (issue 6782): a line that waited is never typed as it was kept.</summary>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class CardColumnRule(IBoardViewReader views, ColumnSkillLine skillLine, IBoardLedger ledger, EventFactory events, HeldLease held)
{
    /// <summary>
    /// The line for the card's column as the waiting line <paramref name="wake"/> is to read now, or null with why the column sends nothing any more.
    /// A first-skill line that names another skill than the card's run does is written to the run first; later skills of a stay keep their own position.
    /// </summary>
    internal async ValueTask<Result<(string? Line, string Why)>> Now(BoardCardDetail card, CardWake wake, CancellationToken cancellationToken)
    {
        var listed = await views.List<BoardBindingRow>(ViewNames.BoardBindings, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var rule = Of(listed.Value, card);
        if (rule?.Skills is not [var first, ..] || rule.Paused)
        {
            return Nothing(rule is null ? "The column's skill was removed while it waited." : "The column's skill was paused while it waited.");
        }

        return await BuildLine(card, rule, first, wake, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<(string? Line, string Why)>> BuildLine(BoardCardDetail card, BoardBindingRow rule, BoardColumnSkill first, CardWake wake, CancellationToken cancellationToken)
    {
        var next = NextSkill(card, wake);
        var chosen = next?.Skill ?? first;
        var line = await skillLine.Of(card, new ColumnSkill(card.Card.Id, chosen.Skill, chosen.Input, string.Empty) { Output = chosen.Output, Args = chosen.Args }, cancellationToken).ConfigureAwait(false);
        if (line.IsError)
        {
            return Refused(line.Error);
        }

        var more = next is { } step ? step.Position < step.Count : rule.Skills!.Count > 1;   // why: caller matched Skills is [var first, ..]
        var asked = line.Value + ColumnSkills.Ask(chosen.Skill, ColumnOutcomes.Asked(rule, more));
        var kept = next is not null ? Results.Success(Unit.Value) : await Keep(card, rule, (wake.Request, asked), cancellationToken).ConfigureAwait(false);
        return kept.IsError ? kept.Error : Results.Success<(string?, string)>((asked, string.Empty));
    }

    // why: SendNext advances through the stay's own skill list (position >= 2), never back to the rule's first skill or across stays
    private static (BoardColumnSkill Skill, int Position, int Count)? NextSkill(BoardCardDetail card, CardWake wake)
    {
        if (card.Card.ColumnRun is not { } run || !CardColumnLines.SameStay(wake.Hash, run.Entry))
        {
            return null;
        }

        return run switch
        {
            { Position: > 1 } when string.Equals(run.Request, wake.Request, StringComparison.Ordinal) && run.Position <= run.Skills.Count
                => (run.Skills[run.Position - 1], run.Position, run.Skills.Count),
            { Reported: ColumnReport.Done } when !string.Equals(run.Request, wake.Request, StringComparison.Ordinal) && run.Position < run.Skills.Count
                => (run.Skills[run.Position], run.Position + 1, run.Skills.Count),
            _ => null,
        };
    }

    // why: the card's run names the skills its agent may report and advance through, so any change to the list is written before the line is typed
    private async ValueTask<Result<Unit>> Keep(BoardCardDetail card, BoardBindingRow rule, (string Request, string Line) at, CancellationToken cancellationToken)
    {
        if (card.Card.ColumnRun is not { } run || !string.Equals(run.Request, at.Request, StringComparison.Ordinal) || rule.Skills is not { Count: > 0 }
            || run.Skills.SequenceEqual(rule.Skills))
        {
            return Unit.Value;
        }

        if (held.Current is not { } grant)
        {
            return BoardBindings.NotRunning();
        }

        // why: the rule's revision and the card's line time let a rule changed back to an earlier skill, or edited after position 1, be written again
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(at.Line)))[..16];
        var key = string.Create(CultureInfo.InvariantCulture, $"board.column.started:{card.Card.Id.Value}:{rule.Id.Value}:{run.Entry}:{rule.Revision}:{hash}:{card.Card.AutoMove?.At.UtcTicks}");
        var started = new BoardColumnStarted(card.Card.Id, run.Entry, rule.Skills, at.Request);
        var recorded = await ledger.Append(events.Entry(EventTypes.BoardColumnStarted, started, key), grant, cancellationToken).ConfigureAwait(false);
        return recorded.IsError ? recorded.Error : Unit.Value;
    }

    private static BoardBindingRow? Of(IReadOnlyList<BoardBindingRow> rules, BoardCardDetail card) =>
        rules.FirstOrDefault(b => b.Board == card.Card.Board && b is { Disabled: false, Skills.Count: > 0 }
            && string.Equals(b.Event, "enter", StringComparison.OrdinalIgnoreCase) && string.Equals(b.Column, card.Card.Column, StringComparison.OrdinalIgnoreCase));

    // a line that can't be built drops the waiting one; any other failure is the caller's
    private static Result<(string? Line, string Why)> Refused(Error error)
    {
        if (string.Equals(error.Code, SindriErrors.WakeSkillValue.Code, StringComparison.Ordinal))
        {
            return Nothing(CardRefusalWords.SkillValueMissing);
        }

        // why: the sentence for a missing skill names the skill and nothing of this computer
        return string.Equals(error.Code, SindriErrors.WakeSkillMissing.Code, StringComparison.Ordinal) ? Nothing(error.Message) : error;
    }

    private static Result<(string? Line, string Why)> Nothing(string why) => Results.Success<(string?, string)>((null, why));
}
