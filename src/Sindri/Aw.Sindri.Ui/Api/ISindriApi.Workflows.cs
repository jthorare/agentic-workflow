using Aw.Kernel;
using Aw.Sindri.Contracts.Workflows;

namespace Aw.Sindri.Ui.Api;

/// <summary>The workflow reads (<see cref="ISindriApi"/>, continued; #2258 PR 8a): the list, one workflow, its runs and one run; the block list, and the writes: Run now, Cancel run (PR 17 part 2a), ops, Activate and Pause (part 2b), Delete (#3312), each sent once.</summary>
internal partial interface ISindriApi
{
    /// <summary>GET /sindri/workflows: every workflow by slug.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The list, or SND-UI-002/003.</returns>
    public Task<Result<WorkflowList>> Workflows(Uri api, CancellationToken cancellationToken);

    /// <summary>GET /sindri/workflows, read for Home's Running panel: the runs under way are in each row's recent runs (#6180).</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The list, or SND-UI-002/003.</returns>
    public Task<Result<WorkflowList>> RunningRuns(Uri api, CancellationToken cancellationToken);

    /// <summary>GET /sindri/workflows?includeArchived=true: every workflow, archived ones too. An archived slug stays reserved, so the create form checks a new short id against these; the page's own list stays live workflows only.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The list with the archived rows, or SND-UI-002/003.</returns>
    public Task<Result<WorkflowList>> WorkflowsIncludingArchived(Uri api, CancellationToken cancellationToken);

    /// <summary>POST /sindri/workflows: makes a workflow, off, from a starter template. A human action, sent once, never retried.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="slug">The new workflow's slug.</param>
    /// <param name="template">The starter template's name.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The new workflow, SND-GRAPH-009 for a slug that is taken, SND-CLI-003 for a bad slug or template, or SND-UI-002/003.</returns>
    public Task<Result<WorkflowCreated>> CreateWorkflow(Uri api, string slug, string template, CancellationToken cancellationToken);

    /// <summary>GET /sindri/workflows/{slug}: one workflow with its shown revision.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="slug">The workflow.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The workflow, SND-GRAPH-008 for an unknown one, SND-CLI-003 for a bad slug, or SND-UI-002/003.</returns>
    public Task<Result<WorkflowView>> Workflow(Uri api, string slug, CancellationToken cancellationToken);

    /// <summary>GET /sindri/workflows/{slug}?revision=latest: one workflow with its newest revision shown, saved but maybe not live (#3303).</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="slug">The workflow.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The workflow, SND-GRAPH-008 for an unknown one, SND-CLI-003 for a bad slug, or SND-UI-002/003.</returns>
    public Task<Result<WorkflowView>> WorkflowNewest(Uri api, string slug, CancellationToken cancellationToken);

    /// <summary>GET /sindri/workflows/{slug}?revision=N: one workflow with one named revision shown, so a run's page reads the graph the run walked (#4786).</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="slug">The workflow.</param>
    /// <param name="revision">The revision, 1 or more.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The workflow with that revision's spec, SND-GRAPH-008 for an unknown workflow or revision, or SND-UI-002/003.</returns>
    public Task<Result<WorkflowView>> WorkflowAt(Uri api, string slug, int revision, CancellationToken cancellationToken);

    /// <summary>GET /sindri/workflows/{slug}/runs: the newest runs, newest first.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="slug">The workflow.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The runs, SND-GRAPH-008 for an unknown workflow, SND-GRAPH-105 for one that is off, or SND-UI-002/003.</returns>
    public Task<Result<WorkflowRunList>> WorkflowRuns(Uri api, string slug, CancellationToken cancellationToken);

    /// <summary>GET /sindri/workflows/{slug}/runs?status=running: the runs that aren't over (queued, running or waiting), newest first.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="slug">The workflow.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The runs, or what <see cref="WorkflowRuns"/> fails with.</returns>
    public Task<Result<WorkflowRunList>> WorkflowRunsGoing(Uri api, string slug, CancellationToken cancellationToken);

    /// <summary>GET /sindri/workflows/{slug}/runs?before=ID: the runs older than <paramref name="before"/>, newest first (#3305: Show older runs; #4557: by the oldest run shown, so a run that came or went meanwhile moves nothing).</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="slug">The workflow.</param>
    /// <param name="before">The id of the oldest run shown.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The page, SND-GRAPH-008 for an unknown workflow, SND-GRAPH-105 for one that is off, or SND-UI-002/003.</returns>
    public Task<Result<WorkflowRunList>> WorkflowRunsPage(Uri api, string slug, string before, CancellationToken cancellationToken);

    /// <summary>GET /sindri/workflow-runs/{run}: one run with every node's input, output and error.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="runId">The run ("&lt;slug&gt;@&lt;revision&gt;:&lt;occurrence&gt;").</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The run, SND-GRAPH-101 for an unknown one, or SND-UI-002/003.</returns>
    public Task<Result<WorkflowRunView>> WorkflowRun(Uri api, string runId, CancellationToken cancellationToken);

    /// <summary>GET /sindri/workflow-runs/{run}/last-message: what the agent step that ended last said (issue 6762).</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="runId">The run.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The message or why there is none, SND-GRAPH-101 for an unknown run, or SND-UI-002/003.</returns>
    public Task<Result<StepMessageView>> LastStepMessage(Uri api, string runId, CancellationToken cancellationToken);

    /// <summary>GET /sindri/workflow-runs/{run}/last-message?node=&amp;item=: what one agent step said last (issue 6762).</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="runId">The run.</param>
    /// <param name="node">The step.</param>
    /// <param name="item">The item's position, 0 for a step that runs once.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The message or why there is none, SND-GRAPH-101 for an unknown run, or SND-UI-002/003.</returns>
    public Task<Result<StepMessageView>> StepMessage(Uri api, string runId, string node, int item, CancellationToken cancellationToken);

    /// <summary>POST /sindri/workflows/{slug}/runs: starts a run of the active revision by hand. A human action, sent once, never retried.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="slug">The workflow.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What the trigger became (started, queued or skipped), SND-GRAPH-105 for a workflow that is off, SND-GRAPH-008 for an unknown one, or SND-UI-002/003.</returns>
    public Task<Result<WorkflowRunStarted>> StartWorkflowRun(Uri api, string slug, CancellationToken cancellationToken);

    /// <summary>POST /sindri/workflows/{slug}/runs with a JSON payload object: starts a run of the active revision by hand with card or trigger context. A human action, sent once, never retried.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="slug">The workflow.</param>
    /// <param name="payloadJson">The JSON object text handed to the workflow's manual trigger, or null for none.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What the trigger became (started, queued or skipped), SND-GRAPH-105 for a workflow that is off, SND-GRAPH-008 for an unknown one, or SND-UI-002/003.</returns>
    public Task<Result<WorkflowRunStarted>> StartWorkflowRun(Uri api, string slug, string? payloadJson, CancellationToken cancellationToken);

    /// <summary>POST /sindri/workflows/{slug}/runs with a revision: runs that saved revision once; the live revision stays (#3691). A human action, sent once, never retried.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="slug">The workflow.</param>
    /// <param name="revision">The saved revision to run.</param>
    /// <param name="payloadJson">The payload as one JSON object, or null for none.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What the trigger became, SND-GRAPH-105 for a workflow that is off, SND-GRAPH-008 for an unknown revision, SND-GRAPH-002 for one that fails the activation checks, or SND-UI-002/003.</returns>
    public Task<Result<WorkflowRunStarted>> StartWorkflowRevisionRun(Uri api, string slug, int revision, string? payloadJson, CancellationToken cancellationToken);

    /// <summary>POST /sindri/workflow-runs/{run}/cancel: asks a run in flight to stop. Sent once.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="runId">The run.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The run, SND-GRAPH-107 for one that already ended, SND-GRAPH-101 for an unknown one, or SND-UI-002/003.</returns>
    public Task<Result<WorkflowRunCancelled>> CancelWorkflowRun(Uri api, string runId, CancellationToken cancellationToken);

    /// <summary>POST /sindri/workflow-runs/{run}/rerun: starts a new run of an ended run's revision from one step; the steps before it keep their stored output (#3204). A human action, sent once, never retried.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="runId">The ended run.</param>
    /// <param name="fromNode">The step to run first again.</param>
    /// <param name="carryOn">True finishes a lost or interrupted agent step on its saved branch; false starts the step over.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What the re-run became, a refusal as served (SND-GRAPH-125 for a run not ended, 126 when an earlier step failed, 108 when an output was cut, 136 for a step that can't be continued), or SND-UI-002/003.</returns>
    public Task<Result<WorkflowRerunStarted>> RerunWorkflowRun(Uri api, string runId, string fromNode, bool carryOn, CancellationToken cancellationToken);

    /// <summary>POST /sindri/workflow-runs/{run}/seen: the owner opened an ended run or dismissed its note, so a failed run leaves Home and the run's notes leave Needs you. Sent once per open of the run page and once per Dismiss.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="runId">The run.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>Whether the run was marked (false for a run that has no notes and did not fail live), a refusal as served, or SND-UI-002/003.</returns>
    public Task<Result<WorkflowRunSeen>> MarkWorkflowRunSeen(Uri api, string runId, CancellationToken cancellationToken);

    /// <summary>POST /sindri/needs-you/notices/clear: the owner clears the notices listed, all in one request (issue 5814).</summary>
    /// <param name="api">The API's address.</param>
    /// <param name="notices">The notices as shown.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>How many went.</returns>
    public Task<Result<Contracts.Notices.NoticesCleared>> ClearNotices(Uri api, IReadOnlyList<Contracts.Notices.ShownNotice> notices,
        CancellationToken cancellationToken);

    /// <summary>POST /sindri/workflow-runs/{run}/nodes/{node}/takeover: the human takes a waiting agent node's agent over. Sent once, never retried.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="runId">The run.</param>
    /// <param name="node">The node.</param>
    /// <param name="itemIndex">The item, 0 for a node that runs once.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The node's new agent state, a refusal as served, or SND-UI-002/003.</returns>
    public Task<Result<AgentNodeControlled>> TakeOverAgentNode(Uri api, string runId, string node, int itemIndex, CancellationToken cancellationToken);

    /// <summary>POST /sindri/workflow-runs/{run}/nodes/{node}/answer: answers a waiting step's question. Sent once, never retried.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="runId">The run.</param>
    /// <param name="node">The node.</param>
    /// <param name="answer">The answer.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What was taken, a refusal as served, or SND-UI-002/003.</returns>
    public Task<Result<StepAnswered>> AnswerStep(Uri api, string runId, string node, AnswerStepBody answer, CancellationToken cancellationToken);

    /// <summary>POST /sindri/workflow-runs/{run}/nodes/{node}/handback: the human hands a taken-over agent node back. Sent once, never retried.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="runId">The run.</param>
    /// <param name="node">The node.</param>
    /// <param name="itemIndex">The item, 0 for a node that runs once.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The node's new agent state, a refusal as served, or SND-UI-002/003.</returns>
    public Task<Result<AgentNodeControlled>> HandBackAgentNode(Uri api, string runId, string node, int itemIndex, CancellationToken cancellationToken);

    /// <summary>GET /sindri/workflows/templates: the templates a new workflow can start from.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The templates, or SND-UI-002/003.</returns>
    public Task<Result<WorkflowTemplateList>> WorkflowTemplates(Uri api, CancellationToken cancellationToken);

    /// <summary>GET /sindri/workflows/blocks: the block types by group, with the config fields the editor's form is made from.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The groups, or SND-UI-002/003.</returns>
    public Task<Result<WorkflowBlockList>> WorkflowBlocks(Uri api, CancellationToken cancellationToken);

    /// <summary>POST /sindri/workflows/{slug}/ops: applies edits made on a revision, all together or not at all. A human action, sent once, never retried.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="slug">The workflow.</param>
    /// <param name="baseRevision">The newest revision the editor read.</param>
    /// <param name="opsJson">The ops, a JSON array of objects with an "op" member.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The revision the ops made, SND-GRAPH-007 when the workflow changed since (the current revision is in the message), SND-GRAPH-008 for an unknown one, or SND-UI-002/003.</returns>
    public Task<Result<WorkflowOpsApplied>> ApplyWorkflowOps(Uri api, string slug, int baseRevision, string opsJson, CancellationToken cancellationToken);

    /// <summary>PUT /sindri/workflows/{slug}: saves a whole graph as a new revision (Undo restores the graph a save replaced). A human action, sent once, never retried.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="slug">The workflow.</param>
    /// <param name="baseRevision">The newest revision the editor read.</param>
    /// <param name="specJson">The graph to save, a JSON object.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The revision it made, SND-GRAPH-007 when the workflow changed since, SND-GRAPH-008 for an unknown one, or SND-UI-002/003.</returns>
    public Task<Result<WorkflowOpsApplied>> ReplaceWorkflow(Uri api, string slug, int baseRevision, string specJson, CancellationToken cancellationToken);

    /// <summary>POST /sindri/workflows/{slug}/activate: turns the newest revision on. Sent once.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="slug">The workflow.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The revision that runs, SND-GRAPH-008 for an unknown workflow, or SND-UI-002/003.</returns>
    public Task<Result<WorkflowActivated>> ActivateWorkflow(Uri api, string slug, CancellationToken cancellationToken);

    /// <summary>POST /sindri/workflows/{slug}/pause: turns the workflow off; its revisions stay saved. Sent once.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="slug">The workflow.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The newest revision, SND-GRAPH-008 for an unknown workflow, or SND-UI-002/003.</returns>
    public Task<Result<WorkflowPaused>> PauseWorkflow(Uri api, string slug, CancellationToken cancellationToken);

    /// <summary>DELETE /sindri/workflows/{slug}: archives an off workflow with no run going and deletes its resources (Workflows page spec §4.9). Sent once.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="slug">The workflow.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The runs kept, the bytes freed and what stayed; SND-GRAPH-114 (active), SND-GRAPH-115 (a run going), SND-GRAPH-008/011, or SND-UI-002/003.</returns>
    public Task<Result<WorkflowArchived>> DeleteWorkflow(Uri api, string slug, CancellationToken cancellationToken);

    /// <summary>POST /sindri/workflows/validate: the checks Activate runs, on one revision of the workflow. A read: it writes nothing (#3803).</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="slug">The workflow.</param>
    /// <param name="revision">The revision to check (the one the page draws), or null for the newest.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>What the checks found, SND-GRAPH-008 for an unknown workflow, or SND-UI-002/003.</returns>
    public Task<Result<WorkflowValidated>> ValidateWorkflow(Uri api, string slug, int? revision, CancellationToken cancellationToken);
}
