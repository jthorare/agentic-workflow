using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Lease;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>The line a column's rule sends as the rule reads now (issue 6782): a line that waited is never typed as it was kept.</summary>
internal sealed class CardColumnRule(IViewReader views, ColumnSkillLine skillLine, ILedgerStore ledger, EventFactory events, HeldLease held)
{
    /// <summary>
    /// The line for the card's column as the line with the id <paramref name="request"/> is to read now, or null with why the column sends nothing any more.
    /// A line that names another skill than the card's run does is written to the run first.
    /// </summary>
    internal async ValueTask<Result<(string? Line, string Why)>> Now(BoardCardDetail card, string request, CancellationToken cancellationToken)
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

        var line = await skillLine.Of(card, new ColumnSkill(card.Card.Id, first.Skill, first.Input, string.Empty) { Output = first.Output }, cancellationToken).ConfigureAwait(false);
        if (line.IsError)
        {
            return Refused(line.Error);
        }

        var asked = line.Value + ColumnSkills.Ask(first.Skill);
        var kept = await Keep(card, rule, (request, asked), cancellationToken).ConfigureAwait(false);
        return kept.IsError ? kept.Error : Results.Success<(string?, string)>((asked, string.Empty));
    }

    // why: the card's run names the one skill its agent may report, so another skill in the line is written before the line is typed
    private async ValueTask<Result<Unit>> Keep(BoardCardDetail card, BoardBindingRow rule, (string Request, string Line) at, CancellationToken cancellationToken)
    {
        if (card.Card.ColumnRun is not { } run || !string.Equals(run.Request, at.Request, StringComparison.Ordinal) || rule.Skills is not [var first, ..]
            || string.Equals(run.Skills[run.Position - 1].Skill, first.Skill, StringComparison.Ordinal))
        {
            return Unit.Value;
        }

        if (held.Current is not { } grant)
        {
            return BoardBindings.NotRunning();
        }

        // why: the time of the card's line lets a rule changed back to an earlier skill be written again
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(at.Line)))[..16];
        var key = string.Create(CultureInfo.InvariantCulture, $"board.column.started:{card.Card.Id.Value}:{rule.Id.Value}:{run.Entry}:{hash}:{card.Card.AutoMove?.At.UtcTicks}");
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

        // why: no later pass finds the repo either, and an error here would hold back each later message of the card
        if (string.Equals(error.Code, SindriErrors.WakeNoRepo.Code, StringComparison.Ordinal))
        {
            return Nothing(CardRefusalWords.NoRepository);
        }

        // why: the sentence for a missing skill names the skill and nothing of this computer
        return string.Equals(error.Code, SindriErrors.WakeSkillMissing.Code, StringComparison.Ordinal) ? Nothing(error.Message) : error;
    }

    private static Result<(string? Line, string Why)> Nothing(string why) => Results.Success<(string?, string)>((null, why));
}
