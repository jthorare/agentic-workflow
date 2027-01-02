using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Context.Core.Linear;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.LinearIssues;

namespace Aw.Sindri.Features;

/// <summary>
/// <see cref="ILinearStatePort"/> over the issue sheet's edit handler (boards spec REQ-9, REQ-10), not its command chain, as 'create_item' uses its handler: the run is already audited and a
/// workflow's owner approved it. Everything from the hands-off check to Linear's answer runs inside the card's gate, so a card that turns hands-off first gets no write, and one that turns
/// hands-off during the write waits for it. It sits in the root namespace because it joins the boards and the Linear issues slices.
/// </summary>
/// <param name="runs">Says which card the run is bound to, and what an earlier attempt saw.</param>
/// <param name="gate">The card's lock and hands-off check.</param>
/// <param name="issues">Sindri's stored issues.</param>
/// <param name="lookups">The team's stored states.</param>
/// <param name="change">The edit handler: the write grant, the conflict check against Linear's live issue, the write and its ledger record.</param>
/// <param name="callers">Enters 'service:workflow' for the handler.</param>
/// <param name="views">Optional view reader to resolve PR-triggered runs (e.g. github.pr.merged) to their uniquely bound board card.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class LinearStateMover(
    IWorkflowRunStore runs, ICardAutomationGate gate, ILinearIssueFacts issues, ILinearSideFacts lookups, ChangeLinearIssueService change, ICallerContextAccessor callers, IViewReader? views = null) : ILinearStatePort
{
    private const int NameLength = 60;

    public async ValueTask<Result<LinearStateMoved>> Move(LinearStateMove move, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(move);
        var run = await runs.Get(move.Run, cancellationToken).ConfigureAwait(false);
        if (run.IsError)
        {
            return run.Error;
        }

        // why: with no card there is no hands-off flag to check, so a run that names none is refused instead of writing unchecked
        var resolvedCard = await ResolveCard(run.Value.Trigger, cancellationToken).ConfigureAwait(false);
        if (resolvedCard.IsError)
        {
            return resolvedCard.Error;
        }

        using var entered = callers.EnterService("workflow");
        return await gate.Automated(resolvedCard.Value, (row, ct) => MoveIssue(move, run.Value, row, ct), cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<BoardCardId>> ResolveCard(string? trigger, CancellationToken cancellationToken)
    {
        if (CardBoundRun.CardOf(trigger) is { } card)
        {
            return card;
        }

        if (views is not null && PrimaryPrOf(trigger) is { } pr)
        {
            var rows = await views.Where<BoardCardRow>(ViewNames.BoardCards, ViewColumn.PrimaryPr, pr, cancellationToken).ConfigureAwait(false);
            if (rows.IsError)
            {
                return rows.Error;
            }

            // why: a removed card doesn't make its PR ambiguous; alone, it is still named so the gate refuses it
            var bound = rows.Value.Any(static r => !r.Removed) ? [.. rows.Value.Where(static r => !r.Removed)] : rows.Value;
            if (bound.Count == 1)
            {
                return bound[0].Id;
            }

            if (bound.Count > 1)
            {
                return SindriErrors.GraphBlockFailed.With($"multiple board cards are bound to pull request '{pr}'; refusing to move a Linear issue");
            }
        }

        return SindriErrors.GraphBlockFailed.With("this run is bound to no board card, so it has no Linear issue to move; nothing was sent (fix: start the workflow with the card's id as 'cardId' in its payload)");
    }

    private static string? PrimaryPrOf(string? trigger)
    {
        if (string.IsNullOrWhiteSpace(trigger))
        {
            return null;
        }

        try
        {
            var json = JsonNode.Parse(trigger) as JsonObject;
            var repo = TextValue(json?["repo"]);
            var number = NumberValue(json?["number"]);
            return repo is not null && number is not null && BoardPr.TryParse($"{repo}#{number}", out var parsedRepo, out var parsedNum)
                ? BoardPr.Format(parsedRepo, parsedNum)
                : null;
        }
        catch (JsonException)   // boundary: a stored trigger that is not JSON names no pull request
        {
            return null;
        }
    }

    private static string? TextValue(JsonNode? node) =>
        node is JsonValue v && v.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s) ? s : null;

    private static string? NumberValue(JsonNode? node) =>
        node is not JsonValue v ? null
        : v.TryGetValue<long>(out var n) ? n.ToString(CultureInfo.InvariantCulture)
        : v.TryGetValue<string>(out var s) && !string.IsNullOrWhiteSpace(s) ? s
        : null;

    private async ValueTask<Result<LinearStateMoved>> MoveIssue(LinearStateMove move, WorkflowRun run, BoardCardRow card, CancellationToken cancellationToken)
    {
        var stored = await Issue(card, cancellationToken).ConfigureAwait(false);
        if (stored.IsError)
        {
            return stored.Error;
        }

        var issue = stored.Value;
        var autoMoveOff = await AutoMoveIsOff(run.Trigger, card, cancellationToken).ConfigureAwait(false);
        if (autoMoveOff.IsError)
        {
            return autoMoveOff.Error;
        }

        if (autoMoveOff.Value)
        {
            return new LinearStateMoved(issue.Key, issue.State.Name, Moved: false, issue.State.Id);
        }

        var states = await States(issue.Team.Key, cancellationToken).ConfigureAwait(false);
        if (states.IsError)
        {
            return states.Error;
        }

        if (Named(states.Value, move.State) is not { } target)
        {
            return NoSuchState(issue.Team.Key, states.Value, move.State);
        }

        var before = await LinearSeenStates.Before(runs, run, move, issue.Key, cancellationToken).ConfigureAwait(false);
        return before.IsError ? before.Error : await Send(issue.Key, before.Value ?? issue.State.Id, target, states.Value, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<bool>> AutoMoveIsOff(string trigger, BoardCardRow card, CancellationToken cancellationToken)
    {
        if (views is null || !BoardSettleTrigger.SaysMerged(trigger, card, out _) || BoardSettleTrigger.StartedByOwner(trigger))
        {
            return false;
        }

        var board = await views.Get<BoardRow>(ViewNames.Boards, card.Board.Value, cancellationToken).ConfigureAwait(false);
        return board.IsError ? board.Error : board.Value is { AutoMove: false };
    }

    private async ValueTask<Result<LinearStateMoved>> Send(string key, string opened, LinearStateOption target, IReadOnlyList<LinearStateOption> states, CancellationToken cancellationToken)
    {
        var request = new ChangeLinearIssueRequest(key, Opened: StateField(opened), Set: StateField(target.Uuid));
        var result = await change.Handle(request, cancellationToken).ConfigureAwait(false);
        if (result.IsError)
        {
            // why: after a write applied (then the re-read failed; a failed record is no error since #5485, the recorder logs it), Linear holds target; on SND-LINEAR-011 it may still hold opened; pre-read errors never touched Linear
            return WasApplied(result.Error) ? Seen(result.Error, key, target.Uuid)
                : string.Equals(result.Error.Code, LinearHubErrors.NoAnswer.Code, StringComparison.Ordinal) && !string.IsNullOrEmpty(opened) ? Seen(result.Error, key, opened)
                : result.Error;
        }

        return result.Value.Conflict is { } conflict
            ? Seen(Changed(key, conflict.Issue.State.Name, states.FirstOrDefault(s => string.Equals(s.Uuid, opened, StringComparison.Ordinal))?.Name), key, conflict.Issue.State.Id)
            : new LinearStateMoved(key, target.Name, Moved: result.Value.Applied?.AlreadyApplied is not true, target.Uuid);
    }

    private async ValueTask<Result<LinearIssueRowView>> Issue(BoardCardRow card, CancellationToken cancellationToken)
    {
        if (card.IssueKey is not { } key)
        {
            return SindriErrors.GraphBlockFailed.With($"the card {card.Id.Value} has no Linear issue, so there is nothing to move (fix: link the card to its issue)");
        }

        var found = await issues.Detail(key, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        if (found.Value is not { Removed: false } issue)
        {
            return SindriErrors.GraphBlockFailed.With($"Sindri has no Linear issue {Clean(key)} of the card {card.Id.Value}; nothing was sent (fix: check that its team is picked in Settings, Connections, Linear)");
        }

        // why: a key can be given to another issue when Linear moves one between teams; the card's uuid says which issue is meant
        return card.Source is { } source && string.Equals(source.Kind, BoardCardSource.Linear, StringComparison.Ordinal) && !source.Same(BoardCardIds.Linear(issue.Row.Record))
            ? SindriErrors.GraphBlockFailed.With($"{Clean(key)} is now another Linear issue than the one the card {card.Id.Value} stands for; nothing was sent (fix: link the card to its issue again)")
            : issue.Row;
    }

    private async ValueTask<Result<IReadOnlyList<LinearStateOption>>> States(string team, CancellationToken cancellationToken)
    {
        var found = await lookups.LookupsForWrite(team, cancellationToken).ConfigureAwait(false);
        return found.IsError ? Results.Failure<IReadOnlyList<LinearStateOption>>(found.Error)
            : found.Value is { } known ? Results.Success(known.States)
            : Results.Failure<IReadOnlyList<LinearStateOption>>(LinearWriteRefusals.TeamNotPicked(team));
    }

    // why: an exact name wins, in case a team has two states that differ only by case
    private static LinearStateOption? Named(IReadOnlyList<LinearStateOption> states, string name) =>
        states.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.Ordinal)) ?? states.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));

    private static Error NoSuchState(string team, IReadOnlyList<LinearStateOption> states, string name) =>
        SindriErrors.GraphBlockFailed.With(states.Count == 0
            ? $"Sindri has no states stored for the Linear team {Clean(team)} yet, so '{Clean(name)}' can't be found; nothing was sent (fix: re-run the step after the next Linear sync)"
            : $"the Linear team {Clean(team)} has no state '{Clean(name)}'; nothing was sent (fix: use one of {string.Join(", ", states.OrderBy(static s => s.Position).Select(static s => $"'{Clean(s.Name)}'"))})");

    private static Error Changed(string key, string now, string? before) =>
        SindriErrors.GraphBlockFailed.With($"{key} is in '{Clean(now)}' in Linear, not in '{Clean(before ?? "another state")}' as this step last saw it; nothing was sent (fix: leave it, or re-run the step to move it from '{Clean(now)}')");

    private static Error Seen(Error error, string key, string state) =>
        error.WithExtension(LinearStateMoved.IssueField, LinearChangeFields.Text(key)).WithExtension(LinearStateMoved.SeenField, LinearChangeFields.Text(state));

    private static bool WasApplied(Error error) =>
        error.Extensions?.FirstOrDefault(static m => string.Equals(m.Key, "outcome", StringComparison.Ordinal)).Value is { ValueKind: JsonValueKind.String } outcome
        && string.Equals(outcome.GetString(), "applied", StringComparison.Ordinal);

    private static Dictionary<string, JsonElement> StateField(string state) => new(StringComparer.Ordinal) { [LinearChangeFields.StateId] = LinearChangeFields.Text(state) };

    // why: Linear's names are other people's text
    private static string Clean(string text) => SafeText.Line(SafeText.Escape(text), NameLength);
}
