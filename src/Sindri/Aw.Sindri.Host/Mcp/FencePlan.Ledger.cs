namespace Aw.Sindri.Host.Mcp;

internal sealed partial record FencePlan
{
    /// <summary>
    /// GET /sindri/ledger for a fenced caller: the one list of event types whose payload holds text written outside Sindri (Linear, GitHub, Slack), or text an agent or a service wrote
    /// that can quote it, with the payload fields to fence. A todo type has no fields here: every string of a todo payload but its ids is fenced (todo spec §4.4).
    /// A new event type goes either here or on the no-outside-text list of LedgerFencePlanTests.
    /// </summary>
    internal static IReadOnlyDictionary<string, FencePlan> LedgerText { get; } = Ledger(
        ("board.created", [new("name")]),
        ("board.card.added", [new("title")]),
        ("board.card.updated", [new("title")]),
        ("board.card.replied", [new("text")]),
        ("board.card.linked", [new("reference"), new("from")]),
        ("board.card.link.conflicted", [new("reference"), new("from")]),
        ("board.card.reopened", [new("reason"), new("revertPr")]),
        ("board.binding.settled", [new("reason")]),
        ("item.created", [new("title"), new("body")]),
        ("item.state-changed", [new("reason")]),
        ("item.handoff", [new("prompt"), new("labels[]"), new("links[].label"), new("links[].url"), new("brief", EveryString: true)]),
        ("project.attached", [new("name"), new("notes"), new("note")]),
        ("project.changed", [new("name"), new("notes"), new("note")]),
        ("project.led.noted", [new("notes")]),
        ("home.row.changed", [new("title"), new("facts[].text"), new("waitsOn"), new("blocksList[].title"), new("blocksList[].via"), new("links[].title"), new("source.name"), new("decision", EveryString: true)]),
        ("home.decision.clarified", [new("ask"), new("text")]),
        ("home.brief.written", [new("lines[]")]),
        ("home.act.failed", [new("reason")]),
        ("request.filed", [new("text")]),
        ("decision.recorded", [new("note")]),
        ("digest.delivered", DigestFields),
        ("digest.marked", DigestFields),
        ("workflow.run.finished", [new("error")]),
        ("workflow.run.cancelled", [new("reason")]),
        ("workflow.node.failed", [new("error")]),
        ("workflow.node.agent.changed", [new("waitingOn")]),
        ("workflow.question", [new("question"), new("choices[]"), new("default")]),
        ("workflow.answered", [new("answer")]),
        ("workflow.notify", [new("title"), new("body")]),
        ("workflow.resume.requested", [new("text"), new("choice")]),
        ("workflow.resume.stopped", [new("reason")]),
        ("workflow.trigger.skipped", [new("reason"), new("deliveryKey")]),
        ("workflow.started", RecipeFields), ("workflow.transition", RecipeFields), ("workflow.refused", RecipeFields), ("workflow.shifted", RecipeFields),
        ("workflow.notified", RecipeFields), ("workflow.expired", RecipeFields), ("workflow.heavy", RecipeFields), ("workflow.injection", RecipeFields),
        ("workflow.retired", RecipeFields), ("workflow.retire.done", RecipeFields),
        ("job.progress", [new("line")]),
        ("job.finished", [new("summary"), new("result", EveryString: true)]),
        ("service.ran", [new("detail")]),
        ("launch.started", [new("tabTitle")]),
        ("launch.failed", [new("message"), new("detail", EveryString: true)]),
        ("launch.owner-waiting", [new("reason"), new("text"), new("detail")]),
        ("model.picked", [new("reason")]),
        ("connection.needs-sign-in", [new("reason")]),
        ("review.fix-sent", [new("failure")]),
        ("todo.added", []), ("todo.changed", []), ("todo.done", []), ("todo.reopened", []), ("todo.removed", []), ("todo.restored", []), ("todo.conflicted", []),
        ("todo.conflict.resolved", []), ("todo.conflict.reopened", []), ("todo.note.held", []), ("todo.note.held.resolved", []), ("todo.note.held.reopened", []),
        ("todo.note.imported", []), ("todo.note.synced", []));

    private static FenceField[] DigestFields => [new("digest.groups[].project"), new("digest.groups[].decisions[].title"), new("digest.groups[].failures[].title"), new("digest.groups[].recoveries[].title")];

    private static FenceField[] RecipeFields => [new("detail", EveryString: true)];

    private static Dictionary<string, FencePlan> Ledger(params (string Type, FenceField[] Fields)[] events) =>
        events.ToDictionary(static e => e.Type, static e => new FencePlan("sindri:ledger", e.Fields), StringComparer.Ordinal);
}
