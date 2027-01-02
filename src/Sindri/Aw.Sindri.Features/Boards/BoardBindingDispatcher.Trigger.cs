using System.Text.Json.Nodes;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Runs;

namespace Aw.Sindri.Features.Boards;

internal sealed partial class BoardBindingDispatcher
{
    private static string BuildTriggerJson(BoardBindingRow binding, BoardCardRow card, string transitionEvent,
        IReadOnlyDictionary<string, string> inputs, long moveSequence)
    {
        var payload = new JsonObject();
        foreach (var (key, value) in inputs)
        {
            payload[key] = value;
        }

        // why: CardBoundRun.CardOf reads trigger.payload.cardId; always stamp cardId, title, and issueKey so templates and hands-off cancellation bind reliably
        payload["cardId"] = card.Id.Value;
        payload["title"] ??= card.Title;
        if (card.IssueKey is { Length: > 0 } issueKey)
        {
            payload["issueKey"] ??= issueKey;
        }
        var trigger = new JsonObject
        {
            ["kind"] = BoardRunTrigger.Kind,
            ["bindingId"] = binding.Id.Value,
            ["bindingRevision"] = binding.Revision,
            ["event"] = transitionEvent,
            ["column"] = binding.Column,
            ["destination"] = card.Column,
            ["moveSeq"] = moveSequence,
            ["cardId"] = card.Id.Value,
            [CardBoundRun.StampedField] = card.Id.Value,
            ["payload"] = payload,
        };
        if (binding.OutcomeDestination is { Length: > 0 } || binding.Skills is not null)
        {
            // why: the outcome move (issue 5567) and the skills after the run happen only when nobody moved the card since this version
            trigger[BoardRunTrigger.CardVersionField] = card.Version;
        }

        return trigger.ToJsonString();
    }
}
