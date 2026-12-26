using System.Security.Cryptography;
using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Sends a column's skill line to the card's agent (issue 6782), under the card's lock. The request id comes from the card and the event key, so one
/// key is one message across repeats and a restart. A refusal comes before the message is kept, so it uses up no key.
/// </summary>
internal sealed class ColumnSkills(IBoardCards cards, ICardAutomationGate gate, ICardWakes wakes, ICardLiveAgent live, CardColumnLines lines, ColumnSkillLine skillLine) : IColumnSkills
{
    private const int KeyMax = 200;

    public async ValueTask<Result<ColumnSkillSent>> Send(ColumnSkill skill, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(skill);
        if (string.IsNullOrWhiteSpace(skill.EventKey) || skill.EventKey.Length > KeyMax)
        {
            return SindriErrors.InvalidInput.With("a column's skill needs an event key of 200 characters at most; nothing was sent");
        }

        var request = Request(skill);
        var known = await wakes.Find(request, cancellationToken).ConfigureAwait(false);
        if (known.IsError)
        {
            return known.Error;
        }

        // why: a line that waits goes through the card again: after a stop between keeping it and starting the agent, only that starts one
        // why: a repeat says where the line stands. It can't tell from the text whether this line started the agent: a later one may read the same
        return known.Value is { State: not CardWakeState.Waiting } done
            ? new ColumnSkillSent(Outcome(done.State), done.Launch)
            : await gate.Automated(skill.Card, (_, held) => Held(skill, request, known.Value, held), cancellationToken).ConfigureAwait(false);
    }

    private static string Request(ColumnSkill skill)
    {
        var hex = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"column|{skill.Card.Value}|{skill.EventKey}")));
        return $"{hex[..8]}-{hex[8..12]}-{hex[12..16]}-{hex[16..20]}-{hex[20..32]}";
    }

    private async ValueTask<Result<ColumnSkillSent>> Held(ColumnSkill skill, string request, CardWake? known, CancellationToken cancellationToken)
    {
        var read = await cards.Get(skill.Card, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { Card.Archived: false } card)
        {
            return read.IsError ? read.Error : SindriErrors.CardHandsOff.With($"The card {skill.Card.Value} is off its board; nothing was sent");
        }

        var message = known is null ? await Message(card, skill, request, cancellationToken).ConfigureAwait(false) : await Waiting(card, skill, known, cancellationToken).ConfigureAwait(false);
        if (message.IsError || message.Value is null)
        {
            return message.IsError ? message.Error : new ColumnSkillSent("cancelled", known?.Launch);
        }

        var told = await live.Tell(card, message.Value, cancellationToken).ConfigureAwait(false);
        return told.IsError ? told.Error : Sent(told.Value);
    }

    private async ValueTask<Result<NewCardWake?>> Message(BoardCardDetail card, ColumnSkill skill, string request, CancellationToken cancellationToken)
    {
        var line = await skillLine.Of(card, skill, cancellationToken).ConfigureAwait(false);
        var stamp = line.IsError ? line.Error : await lines.Stamp(card, cancellationToken).ConfigureAwait(false);
        return stamp.IsError ? stamp.Error : New(card, skill, request, (stamp.Value, line.Value));
    }

    // a line that was kept and not typed: dropped when the card moved on, else the same line again
    private async ValueTask<Result<NewCardWake?>> Waiting(BoardCardDetail card, ColumnSkill skill, CardWake known, CancellationToken cancellationToken)
    {
        var dropped = await lines.Dropped(card, known, cancellationToken).ConfigureAwait(false);
        if (dropped.IsError || dropped.Value)
        {
            return dropped.IsError ? dropped.Error : Results.Success<NewCardWake?>(value: null);
        }

        return New(card, skill, known.Request, (known.Hash, known.Payload));
    }

    // why: the hash of a column's message is the stay in the column it was sent for
    private static NewCardWake New(BoardCardDetail card, ColumnSkill skill, string request, (string Stamp, string Line) at) =>
        new(card.Card.Id, request, at.Stamp, at.Line, CardColumnLines.Source, "column:" + skill.EventKey) { Actor = "service:columns", MayStart = true };

    private static ColumnSkillSent Sent(CardAgentTold told) => new(told.Started ? "started" : told.Resumed ? "resumed" : Outcome(told.Wake.State), told.Launch);

    private static string Outcome(CardWakeState state) => state switch
    {
        CardWakeState.Delivered => "delivered",
        CardWakeState.Uncertain or CardWakeState.Released => "uncertain",
        CardWakeState.Cancelled => "cancelled",
        CardWakeState.Waiting or CardWakeState.Dispatched => "queued",
        _ => throw new System.Diagnostics.UnreachableException(),
    };
}
