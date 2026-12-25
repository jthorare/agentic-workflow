namespace Aw.Sindri.Host.Mcp;

/// <summary>The free-text fields of one tool's result and where the text comes from (context spec §7, API spec §8).</summary>
/// <param name="Source">The fence's source id.</param>
/// <param name="Fields">The fields to fence.</param>
internal sealed record FencePlan(string Source, IReadOnlyList<FenceField> Fields)
{
    /// <summary>pr_wait: the names of the failing checks (forge text).</summary>
    internal static FencePlan PrWait { get; } = new("sindri:pr", [new("failing[]")]);

    /// <summary>
    /// The proposal routes (#4219): every string a model wrote over transcript text, in the list, in one proposal and in what reject and release answer. A field an
    /// answer doesn't have is skipped. The state, tier, held reason, session refs, origin and draft pointer are Sindri's own.
    /// </summary>
    internal static FencePlan Proposals { get; } = new("sindri:proposal",
    [
        new("proposals[].target"), new("proposals[].title"), new("proposal.target"), new("proposal.title"),
        new("rationale"), new("change"), new("files[]"), new("evidence[]"),
    ]);

    /// <summary>sindri_queue: the item titles.</summary>
    internal static FencePlan Queue { get; } = new("sindri:item", [new("groups[].items[].title")]);

    /// <summary>sindri_item: the title and body, by whoever created the item.</summary>
    internal static FencePlan Item { get; } = new("sindri:item", [new("title", "createdBy"), new("body", "createdBy")]);

    /// <summary>sindri_item_timeline: each line, by the entry's actor.</summary>
    internal static FencePlan Timeline { get; } = new("sindri:timeline", [new("entries[].line", "actor")]);

    /// <summary>sindri_pending_decisions: the question (and what a request carried), the note, the notice and the cleared text.</summary>
    internal static FencePlan Decisions { get; } = new("sindri:decision",
    [
        new("decisions[].question", "filedBy"), new("decisions[].note", "decidedBy"),
        new("decisions[].notice"), new("decisions[].cleared"),
        new("questions[].question"), new("questions[].details"),
    ]);

    /// <summary>sindri_job: the summary, each progress line and every string inside the result (a service's result can carry text an agent wrote).</summary>
    internal static FencePlan Job { get; } = new("sindri:job", [new("summary", "startedBy"), new("progress[].line"), new("result", "startedBy", EveryString: true)]);

    /// <summary>workflow_list: each workflow's name, by whoever saved its newest revision, and its trigger in words (a cron with no words is shown as written; the shown revision may be the active one, not the newest, so no author).</summary>
    internal static FencePlan WorkflowList { get; } = new("sindri:workflow", [new("workflows[].name", "changedBy"), new("workflows[].trigger")]);

    /// <summary>workflow_get: the names, the description, each node's title, every string of each node's config (prompts, templates, URLs), the payload field names cut from them and the resource names (the graph validator checks a node type and an edge's output against the known blocks, but not these).</summary>
    internal static FencePlan WorkflowGet { get; } = new("sindri:workflow",
    [
        new("name", "changedBy"), new("spec.name"), new("spec.description"),
        new("spec.nodes[].title"), new("spec.nodes[].config", EveryString: true), new("payloadReads.names[]"),
        new("spec.resources.database.name"), new("spec.resources.sandbox.memory"), new("spec.resources.sandbox.wall"),
    ]);

    /// <summary>workflow_validate: each finding's message, fix, field and node ids (they quote the spec).</summary>
    internal static FencePlan WorkflowValidation { get; } = new("sindri:workflow",
    [
        new("findings[].message"), new("findings[].fix"), new("findings[].field"), new("findings[].nodes[]"),
    ]);

    /// <summary>workflow_runs: each run's subject (a card's title), failure text, its sentence (which quotes the error) and its one-line result (the error's first line or the outputs, which an agent or a service wrote).</summary>
    internal static FencePlan WorkflowRuns { get; } = new("sindri:workflow-run", [new("runs[].subject"), new("runs[].error"), new("runs[].failureSentence"), new("runs[].result")]);

    /// <summary>workflow_run_get: the subject, the failure text, what a trigger carried, the outputs, and each node run's input, output, error and failure sentence (payloads an agent or a service wrote; the sentence quotes the error and the step's title).</summary>
    internal static FencePlan WorkflowRun { get; } = new("sindri:workflow-run",
    [
        new("subject"), new("error"), new("trigger.payload", EveryString: true), new("outputs", EveryString: true), new("outcome.text"),
        new("nodes[].input", EveryString: true), new("nodes[].output", EveryString: true), new("nodes[].error"), new("nodes[].raw"), new("nodes[].failure", EveryString: true), new("nodes[].question.question"), new("nodes[].question.observed"), new("nodes[].question.choices[]"), new("nodes[].question.recommended"),
        new("nodes[].recovery.reason"), new("nodes[].recovery.check.what"), new("nodes[].recovery.check.found"), new("nodes[].recovery.check.question"),
    ]);

    /// <summary>workflow_wait: the failure text, the outputs, the outcome's sentence and each question's text, as workflow_run_get fences them.</summary>
    internal static FencePlan WorkflowWait { get; } = new("sindri:workflow-run",
    [
        new("error"), new("outputs", EveryString: true), new("outcome.text"),
        new("questions[].question"), new("questions[].observed"), new("questions[].choices[]"), new("questions[].recommended"),
    ]);

    /// <summary>sindri_projects: the Linear-sourced text of every card (name, description, lead's name) in the three lists, and the viewer's name; the owner's notes (free text a session reads) and each open PR's title (forge text); the owner's links stay plain.</summary>
    internal static FencePlan Projects { get; } = new("sindri:project",
    [
        new("viewer"),
        new("projects[].name"), new("projects[].description"), new("projects[].lead.name"), new("projects[].notes"),
        new("finished[].name"), new("finished[].description"), new("finished[].lead.name"), new("finished[].notes"),
        new("hidden[].name"), new("hidden[].description"), new("hidden[].lead.name"), new("hidden[].notes"),
        new("projects[].truth.openPrs[].title"), new("finished[].truth.openPrs[].title"), new("hidden[].truth.openPrs[].title"),
    ]);

    /// <summary>sindri_projects for one project: the card's Linear-sourced text, the owner's notes, the viewer's name and each Linear project update's text.</summary>
    internal static FencePlan OneProject { get; } =
        new("sindri:project", [new("viewer"), new("project.name"), new("project.description"), new("project.lead.name"), new("project.notes"), new("project.truth.openPrs[].title"), new("updates[].body")]);

    /// <summary>GET /sindri/projects/linear for a session: each row's Linear name and lead's name.</summary>
    internal static FencePlan LinearProjects { get; } = new("sindri:project", [new("projects[].name"), new("projects[].lead")]);

    /// <summary>GET /sindri/reviews for a session: each PR's forge-sourced title and author, and each unreadable library folder with its reason.</summary>
    internal static FencePlan Reviews { get; } = new("sindri:review",
    [
        new("groups[].sections[].rows[].title"), new("groups[].sections[].rows[].author"),
        new("library.unreadable[].root"), new("library.unreadable[].reason"),
    ]);

    /// <summary>GET /sindri/reviews/{owner}/{repo}/{number} for a session: the PR's forge text (title, author, branch, patches, thread bodies, run names) and the docs' own words (item titles, claim errors, test rows, evidence labels).</summary>
    internal static FencePlan ReviewPage { get; } = new("sindri:review",
    [
        new("pr.title"), new("pr.author"), new("pr.head.branch"),
        new("panels[].data.checks[].title"), new("panels[].data.checks[].detail"),
        new("panels[].data.claims[].error"), new("panels[].data.doc.title"), new("panels[].data.doc.path"), new("panels[].data.doc.items[].title"),
        new("panels[].data.projectDocs[].title"), new("panels[].data.projectDocs[].path"),
        new("panels[].data.rows[].text"), new("panels[].data.runs[].name"),
        new("panels[].data.items[].label"), new("panels[].data.hits[].path"), new("panels[].data.hits[].why"),
        new("panels[].data.threads[].path"), new("panels[].data.threads[].comments[].author"), new("panels[].data.threads[].comments[].body"),
        new("panels[].text"), new("diff.text"), new("diff.groups[].name"), new("diff.groups[].files[].path"), new("diff.groups[].files[].previousPath"),
        new("diff.groups[].files[].patch"), new("diff.groups[].files[].note"),
    ]);

    /// <summary>GET /sindri/library for a session: each broken doc's id, file and findings, and each near miss's file and text (they name the owner's folders and the docs' own words; a broken doc's id is whatever its front matter says).</summary>
    internal static FencePlan Library { get; } = new("sindri:library",
    [
        new("broken[].doc"), new("broken[].path"), new("broken[].errors[].text"),
        new("nearMisses[].path"), new("nearMisses[].text"),
    ]);

    /// <summary>GET /sindri/library/{doc} for a session: every front-matter string, the title, the file path and what its errors say (all of it text from a file somebody wrote; a broken doc keeps a field of the wrong shape as written).</summary>
    internal static FencePlan LibraryDoc { get; } = new("sindri:library",
    [
        new("doc.id"), new("doc.kind"), new("doc.status"), new("doc.project"), new("doc.repos[]"), new("doc.issues[]"),
        new("doc.title"), new("doc.path"), new("doc.errors[].text"),
    ]);

    /// <summary>GET /sindri/linear/issues for a session: the viewer's name and each row's title, then the Linear-typed names nested in the row (state, assignee, project, cycle, labels), which sit inside a row the title already marks.</summary>
    internal static FencePlan LinearIssues { get; } = new("sindri:linear",
    [
        new("viewer.name"), new("rows[].title"),
        new("rows[].state.name", Mark: false), new("rows[].assignee.name", Mark: false), new("rows[].project.name", Mark: false),
        new("rows[].cycle.name", Mark: false), new("rows[].labels[].name", Mark: false),
    ]);

    /// <summary>GET /sindri/linear/issues/{key} for a session: the list row's text, the viewer's name, the description, and each comment's body and author name. The comments and the root carry the trust member; the names nested in the row do not (the golden's form, as in the list).</summary>
    internal static FencePlan LinearIssue { get; } = new("sindri:linear",
    [
        new("viewer.name"), new("title"), new("description"),
        new("state.name", Mark: false), new("assignee.name", Mark: false), new("project.name", Mark: false), new("cycle.name", Mark: false), new("labels[].name", Mark: false),
        new("comments[].author.name"), new("comments[].body"),
    ]);

    /// <summary>GET /sindri/linear/triage for a session (#5249): viewer/assignee names and each triage item's title and Linear-typed names.</summary>
    internal static FencePlan LinearTriage { get; } = new("sindri:linear",
    [
        new("viewer.name"), new("onCall.assigneeName", Mark: false), new("items[].title"),
        new("items[].state.name", Mark: false), new("items[].assignee.name", Mark: false), new("items[].project.name", Mark: false),
        new("items[].cycle.name", Mark: false), new("items[].labels[].name", Mark: false),
    ]);

    /// <summary>GET /sindri/linear/lookups/{team} for a session: the team's name and each state's, member's, label's and cycle's name.</summary>
    internal static FencePlan LinearLookups { get; } = new("sindri:linear", [new("team.name"), new("states[].name"), new("members[].name"), new("labels[].name"), new("cycles[].name")]);

    /// <summary>GET /sindri/linear/connection for a session: each picked team's name.</summary>
    internal static FencePlan LinearConnection { get; } = new("sindri:linear", [new("teams[].name")]);

    /// <summary>GET /sindri/linear/since for a session: each item's title, then the names beside it (who, the old and the new state), inside an item the title already marks.</summary>
    internal static FencePlan LinearSince { get; } = new("sindri:linear", [new("items[].title"), new("items[].actor.name", Mark: false), new("items[].from", Mark: false), new("items[].to", Mark: false)]);

    /// <summary>POST /sindri/linear/issues/{key}/change for a session: the re-read issue, fenced as GET serves it.</summary>
    internal static FencePlan LinearIssueChanged { get; } = new("sindri:linear", [.. LinearIssue.Fields.Select(static f => f with { Path = "issue." + f.Path })]);

    /// <summary>A live Linear project for a caller that asked for the fence (#5489): its name and description. A session's has none to fence.</summary>
    internal static FencePlan LinearProject { get; } = new("sindri:linear", [new("name"), new("description")]);

    /// <summary>One differing title or description of the change route's 409 for a session. The opened value is fenced too: the route compares the text inside the fence the session sent back (#5340).</summary>
    internal static FencePlan LinearConflictField { get; } = new("sindri:linear", [new("opened"), new("linear")]);

    /// <summary>One differing name or description of a project edit's 409 for a session: only Linear's value is text, the opened one is the hash the session sent (#5489).</summary>
    internal static FencePlan LinearProjectConflictField { get; } = new("sindri:linear", [new("linear")]);

    /// <summary>POST /sindri/linear/issues for a session: the new issue's row, fenced as the list serves it.</summary>
    internal static FencePlan LinearIssueCreated { get; } = new("sindri:linear",
    [
        new("issue.title"), new("issue.state.name", Mark: false), new("issue.assignee.name", Mark: false), new("issue.project.name", Mark: false),
        new("issue.cycle.name", Mark: false), new("issue.labels[].name", Mark: false),
    ]);

    /// <summary>POST /sindri/linear/issues/{key}/comments for a session: the comment's text and its author's name.</summary>
    internal static FencePlan LinearCommentWritten { get; } = new("sindri:linear", [new("comment.author.name"), new("comment.body")]);

    /// <summary>POST /sindri/linear/projects/{project}/updates for a session: the update's text as Linear answered it.</summary>
    internal static FencePlan LinearProjectUpdateWritten { get; } = new("sindri:linear", [new("update.body")]);

    /// <summary>memory_search: each recalled fact's text and tags and where it came from (an agent wrote them, perhaps from a connection), and the note.</summary>
    internal static FencePlan MemoryFacts { get; } = new("sindri:memory",
    [
        new("facts[].text"), new("facts[].tags[]"), new("facts[].provenance.workflow"), new("facts[].provenance.run"),
        new("facts[].provenance.item"), new("facts[].provenance.session"),
    ]);

    /// <summary>memory_list: each store's description (whoever made it wrote it).</summary>
    internal static FencePlan MemoryStores { get; } = new("sindri:memory", [new("memories[].description")]);

    /// <summary>memory_create: the new store's description.</summary>
    internal static FencePlan MemoryStore { get; } = new("sindri:memory", [new("store.description")]);

    /// <summary>GET /sindri/boards for a fenced caller: board and card names, the PR titles and authors Context stored from GitHub, the live session titles/issue keys/worktrees, and the issue keys, workspaces, reopen reasons, conflict notes/targets and PR refs of cards and session links.</summary>
    internal static FencePlan Boards { get; } = new("sindri:board",
    [
        new("boards[].name"), new("board.board.name"), new("board.cards[].card.title"), new("board.cards[].partOf"), new("board.cards[].subtasks.children[].issueKey"), new("board.cards[].subtasks.children[].title"), new("board.cards[].subtasks.children[].state"), new("board.cards[].subtasks.children[].board"), new("board.cards[].card.issueKey"), new("board.cards[].card.primaryPr"),
        new("board.cards[].card.source.workspace"), new("board.cards[].card.notes"), new("board.cards[].card.priority"), new("board.cards[].card.due"), new("board.cards[].card.labels"), new("board.cards[].card.reopened.reason"), new("board.cards[].card.reopened.revertPr"),
        new("board.cards[].card.conflicts[].target"), new("board.cards[].card.conflicts[].from"), new("board.cards[].pr.title"), new("board.cards[].pr.author"),
        new("board.removed[].title"), new("board.removed[].issueKey"), new("board.removed[].primaryPr"), new("board.removed[].source.workspace"), new("board.removed[].notes"), new("board.removed[].priority"), new("board.removed[].due"), new("board.removed[].labels"),
        new("board.removed[].reopened.reason"), new("board.removed[].reopened.revertPr"), new("board.removed[].conflicts[].target"), new("board.removed[].conflicts[].from"),
        new("board.saved[].title"), new("board.saved[].issueKey"), new("board.saved[].primaryPr"), new("board.saved[].source.workspace"), new("board.saved[].notes"), new("board.saved[].priority"), new("board.saved[].due"), new("board.saved[].labels"),
        new("board.saved[].reopened.reason"), new("board.saved[].reopened.revertPr"), new("board.saved[].conflicts[].target"), new("board.saved[].conflicts[].from"),
        new("board.prOnly[].pr.title"), new("board.prOnly[].pr.author"),
        new("board.cards[].status.line"), new("board.cards[].status.stage"), new("board.prOnly[].status.line"), new("board.prOnly[].status.stage"), new("board.sessionOnly[].status.line"), new("board.sessionOnly[].status.stage"),
        new("board.sessionOnly[].title"), new("board.sessionOnly[].issueKey"), new("board.sessionOnly[].worktree"),
        new("sessions[].issueKey"), new("sessions[].primaryPr"),
        new("board.cards[].latestRun.recovery.reason"), new("board.cards[].latestRun.recovery.check.what"), new("board.cards[].latestRun.recovery.check.found"), new("board.cards[].latestRun.recovery.check.question"),
        new("board.cards[].latestRun.outcome.text"),
    ]);

    /// <summary>GET /sindri/sessions for a fenced caller: the session titles, as GET /sindri/boards has them.</summary>
    internal static FencePlan Sessions { get; } = new("sindri:session", [new("sessions[].title"), new("recentlyEnded[].session.title")]);

    /// <summary>GET /sindri/sessions/{provider}/{id} for a fenced caller: the session's title.</summary>
    internal static FencePlan Session { get; } = new("sindri:session", [new("session.title")]);

    /// <summary>board_pr_radar for a fenced caller (Boards PR 8, D14): the forge text of each PR the radar flags (title, author, the PR reference and the board's name). The Mate reads this to answer "which open PRs are getting left behind?", so none of it may act as an instruction. Raw PR bodies and comments are never in the answer.</summary>
    internal static FencePlan BoardPrRadar { get; } = new("sindri:board", [new("prs[].title"), new("prs[].author"), new("prs[].pr"), new("prs[].board")]);

    /// <summary>board_create and board_settings_update for a fenced caller: the board's name.</summary>
    internal static FencePlan BoardCreated { get; } = new("sindri:board", [new("board.name")]);

    /// <summary>POST /sindri/boards/{board}/sync-linear and board_sync_linear for a fenced caller (issue 5524): the project key.</summary>
    internal static FencePlan BoardLinearSynced { get; } = new("sindri:board", [new("projectKey")]);

    /// <summary>GET /sindri/boards/{board}/bindings and board_bindings_list for a fenced caller: action names, filter strings and input templates.</summary>
    internal static FencePlan BoardBindings { get; } = new("sindri:board",
    [
        new("bindings[].actionName"), new("bindings[].filter.issueKeyPrefix"), new("bindings[].filter.sourceKind"),
        new("bindings[].filter.titleContains"), new("bindings[].inputMap", EveryString: true),
    ]);

    /// <summary>POST /sindri/boards/{board}/bindings, state update and board_binding_* MCP writes for a fenced caller: action name, filter strings and input templates.</summary>
    internal static FencePlan BoardBinding { get; } = new("sindri:board",
    [
        new("binding.actionName"), new("binding.filter.issueKeyPrefix"), new("binding.filter.sourceKind"),
        new("binding.filter.titleContains"), new("binding.inputMap", EveryString: true),
    ]);

    /// <summary>GET /sindri/home for a fenced caller: each row's title and fact texts. A lane's question or an alert's words came from another program, and an agent session reads them (issue 4918, aw-meta owner queue bridge).</summary>
    internal static FencePlan HomeRows { get; } = new("sindri:decision",
    [
        new("needsYou[].title"), new("needsYou[].facts[].text"), new("needsYou[].decision.nextAction"), new("needsYou[].decision.project"),
        new("moving[].title"), new("moving[].facts[].text"), new("moving[].decision.nextAction"), new("moving[].decision.project"),
    ]);

    /// <summary>GET /sindri/home/rows/{id} of a decision for a fenced caller: the title and every text the asker or a person wrote (issue 5251).</summary>
    internal static FencePlan HomeDecision { get; } = new("sindri:decision",
    [
        new("row.title"), new("ask.decision"), new("ask.observed"), new("ask.options[]"), new("ask.recommended"), new("ask.tradeoff"), new("ask.proof[]"), new("ask.default"),
        new("ask.target.cardTitle"), new("ask.effects[].option"), new("ask.effects[].effect"), new("ask.clarification.text"),
    ]);

    /// <summary>GET /sindri/digest for a fenced caller (issue 5255): each project heading and each entry's title (decision, failure, recovery).</summary>
    internal static FencePlan Digest { get; } = new("sindri:digest",
    [
        new("latest.groups[].project"),
        new("latest.groups[].decisions[].title"),
        new("latest.groups[].failures[].title"),
        new("latest.groups[].recoveries[].title"),
    ]);

    /// <summary>GET /sindri/board-cards/{card} and board_card_* answers for a fenced caller (issue 5247): the card's title, issue key, workspace, PR refs and reopen reason, and the text of each link, conflict and history line.</summary>
    internal static FencePlan BoardCard { get; } = new("sindri:board",
    [
        new("card.title"), new("card.issueKey"), new("card.primaryPr"), new("card.source.workspace"), new("card.reopened.reason"), new("card.reopened.revertPr"),
        new("card.notes"), new("card.priority"), new("card.due"), new("card.labels"), new("status.line"), new("status.stage"),
        // the seat (issue 6030): alone as the seat read answers it, and in the card's 'agent'
        new("waiting[].text"), new("lastTerminal"), new("question.choices[]"), new("refusal.detail"), new("recovery.reason"), new("recovery.check.what"), new("recovery.check.found"), new("recovery.check.question"),
        new("agent.waiting[].text"), new("agent.lastTerminal"), new("agent.question.choices[]"), new("agent.refusal.detail"), new("agent.recovery.reason"), new("agent.recovery.check.what"), new("agent.recovery.check.found"), new("agent.recovery.check.question"),
        new("card.conflicts[].target"), new("card.conflicts[].from"), new("links[].reference"), new("links[].from"),
        new("replies[].text"), new("replies[].caller"), new("reply.question"), new("reply.observed"), new("reply.choices[]"), new("reply.recommended"), new("reply.lastMessage"), new("history[].title"), new("history[].issueKey"), new("history[].reason"), new("history[].from"), new("history[].target"), new("history[].replaced"),
    ]);

    /// <summary>GET /sindri/todos for a fenced caller: each todo's text (by its last writer) and the two texts of an open conflict.</summary>
    internal static FencePlan Todos { get; } = new("sindri:todo", [new("todos[].text", "lastBy"), new("todos[].conflict.sindri.text"), new("todos[].conflict.obsidian.text")]);

    /// <summary>GET /sindri/todos/{id} for a fenced caller: the todo's text and the two texts of an open conflict.</summary>
    internal static FencePlan OneTodo { get; } = new("sindri:todo", [new("todo.text", "lastBy"), new("todo.conflict.sindri.text"), new("todo.conflict.obsidian.text")]);

    /// <summary>sindri_todo's answer: the accepted write holds ids, numbers and a date, so this fences the one field an echoed todo would carry (todo spec §4.4).</summary>
    internal static FencePlan TodoWrite { get; } = new("sindri:todo", [new("text", "by")]);
}
