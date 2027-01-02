using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Finds the column skills that wait for an agent's word. It names the same agent that <see cref="FinishColumnSkillService"/> takes the word from.</summary>
[AwService(AwServiceLifetime.Scoped, typeof(IUnreportedColumnSkills))]
internal sealed class UnreportedColumnSkills(
    BoardBindings store, ICardWakes wakes, IBoardCards cards, ICardAutomationGate gate, ICardColumnEntry entries) : IUnreportedColumnSkills
{
    public async ValueTask<Result<IReadOnlyList<UnreportedColumnSkill>>> Of(IReadOnlyCollection<LaunchId> launches, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(launches);
        if (launches.Count == 0)
        {
            return Results.Success<IReadOnlyList<UnreportedColumnSkill>>([]);
        }

        var listed = await store.Views.List<BoardCardRow>(ViewNames.BoardCards, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        List<BoardCardRow> open = [.. listed.Value.Where(Waits)];
        if (open.Count == 0)
        {
            return Results.Success<IReadOnlyList<UnreportedColumnSkill>>([]);
        }

        var rows = await store.Views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        return rows.IsError ? rows.Error : await Among(open, rows.Value, launches, cancellationToken).ConfigureAwait(false);
    }

    public ValueTask<Result<bool>> Silent(UnreportedColumnSkill skill, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(skill);
        return gate.Automated(skill.Card, (card, ct) => Say(skill, card, ct), cancellationToken);
    }

    // why: a card that already waits for a person says so until the agent reports or the card moves, so it is not asked about twice
    private static bool Waits(BoardCardRow card) =>
        card is { Archived: false, Removed: false, HandsOff: false, ColumnRun: { Reported: null, Request.Length: > 0 } }
        && !string.Equals(card.AutoMove?.Reason, BoardAutoMoveReasons.OutcomeStays, StringComparison.Ordinal);

    private static bool Arrived(CardWake line) => line.State is CardWakeState.Delivered or CardWakeState.Uncertain or CardWakeState.Released;

    private async ValueTask<Result<IReadOnlyList<UnreportedColumnSkill>>> Among(
        List<BoardCardRow> open, IReadOnlyList<LaunchRow> rows, IReadOnlyCollection<LaunchId> launches, CancellationToken cancellationToken)
    {
        // why: a workflow step's agent reports to its run, so only an agent outside one is asked for a column's outcome
        var asked = rows.Where(r => r.Step is { Instance: null, Run: null } && launches.Contains(r.Id))
            .Select(static r => r.Id.Value).ToHashSet(StringComparer.Ordinal);
        List<UnreportedColumnSkill> found = [];
        foreach (var card in open)
        {
            var run = card.ColumnRun!;   // why: Waits keeps only cards with a run
            var line = await wakes.Find(run.Request, cancellationToken).ConfigureAwait(false);
            if (line.IsError)
            {
                return line.Error;
            }

            if (line.Value is not { Launch: { } sent } wake || !Arrived(wake))
            {
                continue;
            }

            var speaker = CardCallerAgent.Speaker(rows, sent);
            if (!asked.Contains(speaker))
            {
                continue;
            }

            var one = await Skill(card, run, (LaunchId.From(speaker), wake.Typed ?? wake.At), cancellationToken).ConfigureAwait(false);
            if (one.IsError)
            {
                return one.Error;
            }

            if (one.Value is { } skill)
            {
                found.Add(skill);
            }
        }

        return found;
    }

    // the card's current skill, or null when the card left the column it was sent for
    private async ValueTask<Result<UnreportedColumnSkill?>> Skill(
        BoardCardRow card, ColumnSequence run, (LaunchId Launch, DateTimeOffset? Sent) to, CancellationToken cancellationToken)
    {
        var here = await Here(card, run, cancellationToken).ConfigureAwait(false);
        if (here.IsError || !here.Value)
        {
            return here.IsError ? here.Error : Results.Success<UnreportedColumnSkill?>(value: null);
        }

        var ask = await Ask(card, run, cancellationToken).ConfigureAwait(false);
        return ask.IsError ? ask.Error
            : new UnreportedColumnSkill(card.Id, to.Launch, run.Entry, run.Position, run.Skills[run.Position - 1].Skill, ask.Value, to.Sent);
    }

    // why: a card keeps its last run after it leaves the column, and that run asks for nothing any more
    private async ValueTask<Result<bool>> Here(BoardCardRow card, ColumnSequence run, CancellationToken cancellationToken)
    {
        var board = await store.Views.Get<BoardRow>(ViewNames.Boards, card.Board.Value, cancellationToken).ConfigureAwait(false);
        if (board.IsError || board.Value is not { Archived: false })
        {
            return board.IsError ? board.Error : false;
        }

        var read = await cards.Get(card.Id, cancellationToken).ConfigureAwait(false);
        if (read.IsError || read.Value is not { } detail)
        {
            return read.IsError ? read.Error : false;
        }

        var entry = await entries.Current(detail, cancellationToken).ConfigureAwait(false);
        return entry.IsError ? entry.Error : entry.Value.Entry == run.Entry;
    }

    private async ValueTask<Result<string>> Ask(BoardCardRow card, ColumnSequence run, CancellationToken cancellationToken)
    {
        var rules = await store.Views.Where<BoardBindingRow>(ViewNames.BoardBindings, ViewColumn.Board, card.Board.Value, cancellationToken)
            .ConfigureAwait(false);
        if (rules.IsError)
        {
            return rules.Error;
        }

        var words = CardColumnRule.Of(rules.Value, card) is { } rule ? ColumnOutcomes.Asked(rule, run.Position < run.Skills.Count) : null;
        return ColumnSkills.Ask(run.Skills[run.Position - 1].Skill, words).TrimStart();
    }

    private async ValueTask<Result<bool>> Say(UnreportedColumnSkill skill, BoardCardRow card, CancellationToken cancellationToken)
    {
        if (!Waits(card) || card.ColumnRun is not { } run || run.Entry != skill.Entry || run.Position != skill.Position)
        {
            return false;
        }

        var here = await Here(card, run, cancellationToken).ConfigureAwait(false);
        if (here.IsError || !here.Value)
        {
            return here;
        }

        if (store.Held.Current is not { } grant)
        {
            return BoardBindings.NotRunning();
        }

        var said = new BoardBindingSettled(card.Id, Moved: false, BoardAutoMoveReasons.OutcomeStays)
        {
            Detail = $"{skill.Skill} has no outcome: its agent went idle and did not say how it ended. Reply to the card to go on, or move the card by hand.",
        };

        // why: the time of the card's line lets the notice come back after another line took its place
        var key = string.Create(CultureInfo.InvariantCulture, $"board.column.silent:{card.Id.Value}:{run.Entry}:{run.Position}:{card.AutoMove?.At.UtcTicks}");
        var recorded = await store.Ledger.Append(store.Events.Entry(EventTypes.BoardBindingSettled, said, key), grant, cancellationToken).ConfigureAwait(false);
        return recorded.IsError ? recorded.Error : true;
    }
}
