using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Data;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Ledger;
using Aw.Sindri.Infrastructure.Workflow;
using Microsoft.Data.Sqlite;

namespace Aw.Sindri.Infrastructure.Launch;

/// <summary>Checks the persisted binding, never the prompt or the current projection. Provider I/O follows commit.</summary>
internal sealed class CardStageLaunches(LedgerDatabase database)
{
    private const string Moves =
            "SELECT seq, type, json_extract(payload_json,'$.column') FROM events " +
            "WHERE type IN ($added,$moved,$reopened,$removed) AND json_extract(payload_json,'$.card') = $card " +
            "ORDER BY seq DESC LIMIT 2 ";

    private const string Reserve =
            "INSERT INTO card_stage_session(card_id,stage_id,state,launch_id,provider,worktree) " +
            "SELECT $card,$stage,'starting',$launch,$agent,$worktree " +
            // One seat per card, whatever the stage. A paused row holds it too: no exit of that agent is proven.
            "WHERE NOT EXISTS (SELECT 1 FROM card_stage_session WHERE card_id=$card AND state<>'ended') " +
            "ON CONFLICT(card_id,stage_id) DO UPDATE SET " +
            "generation=generation+1, launch_id=excluded.launch_id, state='starting', worktree=excluded.worktree " +
            "WHERE provider=excluded.provider AND provider_session IS NULL AND launch_id<>excluded.launch_id " +
            "AND state='ended' " +
            "AND NOT EXISTS (SELECT 1 FROM card_stage_turn WHERE card_id=$card AND stage_id=$stage " +
            "AND state IN ('dispatched','uncertain')) ";

    // No event argument here: chat can never opt into the workflow-only exit exception.
    internal ValueTask<Result<string>> ChatStage(BoardCardId card, string stage, long moveSequence, CancellationToken cancellationToken) =>
        RecipeSessions.Write(database, async ValueTask<Result<string>> (session, ct) =>
        {
            var moves = await ReadMoves(session, card.Value, ct).ConfigureAwait(false);
            if (moves.IsError)
            {
                return moves.Error;
            }

            return Owner(moves.Value, moveSequence, stage, BoardBindingRules.EventAction) is { } current ? current : Stale();
        }, cancellationToken);

    internal ValueTask<Result<Unit>> Check(LaunchRequest request, bool dispatch, CancellationToken cancellationToken) =>
        request.Node is not { } node ? ValueTask.FromResult(Results.Success(Unit.Value)) :
            RecipeSessions.Write(database, async ValueTask<Result<Unit>> (session, ct) =>
            {
                var run = await SqliteWorkflowRunStore.FindRun(session, node.Run, ct).ConfigureAwait(false);
                if (run.IsError || run.Value is null)
                {
                    return run.IsError ? run.Error : SindriErrors.CardConflict.With("The workflow run no longer exists.");
                }

                return await CheckRun(session, request, run.Value, dispatch, ct).ConfigureAwait(false);
            }, cancellationToken);

    private static JsonObject? Origin(string trigger)
    {
        var parsed = JsonNode.Parse(trigger) as JsonObject;
        return parsed?["kind"]?.ToString() == WorkflowRunNumbers.Rerun ? parsed["original"] as JsonObject : parsed;
    }

    private static ValueTask<Result<Unit>> CheckRun(ISqliteSession session, LaunchRequest request, WorkflowRun run, bool dispatch, CancellationToken ct)
    {
        var trigger = Origin(run.Trigger);
        if (trigger?["kind"]?.ToString() != "board_binding")
        {
            return ValueTask.FromResult(Results.Success(Unit.Value));
        }

        if (CardBoundRun.CardOf(run.Trigger) is not { } card || trigger["cardId"]?.ToString() != card.Value
            || trigger["moveSeq"] is not JsonValue value || !value.TryGetValue<long>(out var sequence))
        {
            return ValueTask.FromResult<Result<Unit>>(Stale());
        }

        var binding = Binding.From(card, sequence, trigger);
        return CheckBinding(session, request, binding, dispatch, ct);
    }

    private sealed record Binding(string Card, long Sequence, string? Stage, string? Destination, string? Action)
    {
        internal static Binding From(BoardCardId card, long sequence, JsonObject trigger) =>
            new(card.Value, sequence, trigger["column"]?.ToString(), trigger["destination"]?.ToString(), trigger["event"]?.ToString());
    }

    private static async ValueTask<Result<Unit>> CheckBinding(ISqliteSession session, LaunchRequest request, Binding binding, bool dispatch, CancellationToken ct)
    {
        var moves = await ReadMoves(session, binding.Card, ct).ConfigureAwait(false);
        if (moves.IsError)
        {
            return moves.Error;
        }

        var stage = Owner(moves.Value, binding.Sequence, binding.Destination, binding.Action);
        if (stage is null || !string.Equals(stage, binding.Stage, StringComparison.OrdinalIgnoreCase))
        {
            return Stale();
        }

        return dispatch ? await Claim(session, request, binding.Card, stage, ct).ConfigureAwait(false) : Unit.Value;
    }

    private static Error Stale() => SindriErrors.CardConflict.With("The binding no longer matches the latest card move. Refresh the card.");

    private static ValueTask<Result<IReadOnlyList<Move>>> ReadMoves(ISqliteSession session, string card, CancellationToken ct) =>
        RecipeSessions.List(session, new SqlStatement(Moves, c => c.Bind("$card", card)
            .Bind("$added", EventTypes.BoardCardAdded).Bind("$moved", EventTypes.BoardCardMoved)
            .Bind("$reopened", EventTypes.BoardCardReopened).Bind("$removed", EventTypes.BoardCardRemoved)), MoveMapper.Instance, ct);

    // Only a workflow bound to the exit gets the source. Returning to the same destination has a different sequence.
    private static string? Owner(IReadOnlyList<Move> moves, long sequence, string? destination, string? action)
    {
        if (moves.Count == 0 || moves[0].Sequence != sequence || moves[0].Column is not { } current ||
            !string.Equals(current, destination, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return action switch
        {
            BoardBindingRules.EventExit when moves.Count == 2 && moves[0].Type == EventTypes.BoardCardMoved &&
                !string.Equals(current, moves[1].Column, StringComparison.OrdinalIgnoreCase) => moves[1].Column,
            BoardBindingRules.EventEnter or BoardBindingRules.EventAction => current,
            _ => null,
        };
    }

    private static async ValueTask<Result<Unit>> Claim(ISqliteSession session, LaunchRequest request, string card, string stage, CancellationToken ct)
    {
        var written = await RecipeSessions.Execute(session, new SqlStatement(Reserve, c => c.Bind("$card", card).Bind("$stage", stage)
            .Bind("$launch", request.Launch.Value).Bind("$agent", request.Agent.Value).Bind("$worktree", request.Worktree)), ct).ConfigureAwait(false);
        if (written.IsError)
        {
            return written.Error;
        }

        return written.Value == 1 ? Unit.Value : SindriErrors.LaunchSessionWait.With("The card already has an agent. Wait for confirmed exit before starting another.");
    }

    private sealed record Move(long Sequence, string Type, string? Column);

    private sealed class MoveMapper : IRowMapper<Move>
    {
        internal static readonly MoveMapper Instance = new();

        public Move Map(SqliteDataReader reader) => new(reader.GetInt64(0), reader.GetString(1), reader.IsDBNull(2) ? null : reader.GetString(2));
    }
}
