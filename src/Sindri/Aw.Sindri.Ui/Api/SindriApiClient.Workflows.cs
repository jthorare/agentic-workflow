using System.Text.Json;
using Aw.Kernel;
using Aw.Sindri.Contracts.Routes;
using Aw.Sindri.Contracts.Workflows;
using Aw.Sindri.Ui.Api.Workflows;

namespace Aw.Sindri.Ui.Api;

/// <summary>The workflow reads (<see cref="SindriApiClient"/>, continued; #2258 PR 8a): the reads are GETs; Run now, Cancel run, ops, Activate and Pause are POSTs and Delete is a DELETE, each sent once.</summary>
internal sealed partial class SindriApiClient
{
    /// <inheritdoc />
    public Task<Result<WorkflowList>> Workflows(Uri api, CancellationToken cancellationToken) =>
        Get<WorkflowList>(api, WorkflowRoutes.List(), cancellationToken);

    /// <inheritdoc />
    public Task<Result<WorkflowList>> RunningRuns(Uri api, CancellationToken cancellationToken) => Workflows(api, cancellationToken);

    /// <inheritdoc />
    public Task<Result<WorkflowList>> WorkflowsIncludingArchived(Uri api, CancellationToken cancellationToken) =>
        Get<WorkflowList>(api, WorkflowRoutes.ListAll(), cancellationToken);

    /// <inheritdoc />
    public Task<Result<WorkflowCreated>> CreateWorkflow(Uri api, string slug, string template, CancellationToken cancellationToken) =>
        Call<WorkflowCreated>(api, HttpMethod.Post, WorkflowRoutes.Create(), cancellationToken,
            new CallOptions(Content: Payload.From(new CreateWorkflowBody(slug, template), Json)));

    /// <inheritdoc />
    public Task<Result<WorkflowView>> Workflow(Uri api, string slug, CancellationToken cancellationToken) =>
        Get<WorkflowView>(api, WorkflowRoutes.One(slug), cancellationToken);

    /// <inheritdoc />
    public Task<Result<WorkflowView>> WorkflowAt(Uri api, string slug, int revision, CancellationToken cancellationToken) =>
        Get<WorkflowView>(api, WorkflowRoutes.At(slug, revision), cancellationToken);

    /// <inheritdoc />
    public Task<Result<WorkflowView>> WorkflowNewest(Uri api, string slug, CancellationToken cancellationToken) =>
        Get<WorkflowView>(api, WorkflowRoutes.Newest(slug), cancellationToken);

    /// <inheritdoc />
    public Task<Result<WorkflowRunList>> WorkflowRuns(Uri api, string slug, CancellationToken cancellationToken) =>
        Get<WorkflowRunList>(api, WorkflowRoutes.Runs(slug), cancellationToken);

    /// <inheritdoc />
    public Task<Result<WorkflowRunList>> WorkflowRunsGoing(Uri api, string slug, CancellationToken cancellationToken) =>
        Get<WorkflowRunList>(api, WorkflowRoutes.RunsGoing(slug), cancellationToken);

    /// <inheritdoc />
    public Task<Result<WorkflowRunList>> WorkflowRunsPage(Uri api, string slug, string before, CancellationToken cancellationToken) =>
        Get<WorkflowRunList>(api, WorkflowRoutes.Runs(slug, before), cancellationToken);

    /// <inheritdoc />
    public Task<Result<WorkflowRunView>> WorkflowRun(Uri api, string runId, CancellationToken cancellationToken) =>
        Get<WorkflowRunView>(api, WorkflowRoutes.Run(runId), cancellationToken);

    /// <inheritdoc />
    public Task<Result<StepMessageView>> LastStepMessage(Uri api, string runId, CancellationToken cancellationToken) =>
        Get<StepMessageView>(api, WorkflowRoutes.LastMessage(runId), cancellationToken);

    /// <inheritdoc />
    public Task<Result<StepMessageView>> StepMessage(Uri api, string runId, string node, int item, CancellationToken cancellationToken) =>
        Get<StepMessageView>(api, WorkflowRoutes.LastMessage(runId, node, item), cancellationToken);

    /// <inheritdoc />
    public Task<Result<WorkflowRunStarted>> StartWorkflowRun(Uri api, string slug, CancellationToken cancellationToken) =>
        StartWorkflowRun(api, slug, payloadJson: null, cancellationToken);

    /// <inheritdoc />
    public Task<Result<WorkflowRunStarted>> StartWorkflowRun(Uri api, string slug, string? payloadJson, CancellationToken cancellationToken) =>
        Call<WorkflowRunStarted>(api, HttpMethod.Post, WorkflowRoutes.Runs(slug), cancellationToken,
            new CallOptions(Content: Payload.From(new RunWorkflowBody(payloadJson), Json)));

    /// <inheritdoc />
    public Task<Result<WorkflowRunStarted>> StartWorkflowRevisionRun(Uri api, string slug, int revision, string? payloadJson, CancellationToken cancellationToken) =>
        Call<WorkflowRunStarted>(api, HttpMethod.Post, WorkflowRoutes.Runs(slug), cancellationToken,
            new CallOptions(Content: Payload.From(new RunWorkflowBody(payloadJson, revision), Json)));

    /// <inheritdoc />
    public Task<Result<WorkflowRunCancelled>> CancelWorkflowRun(Uri api, string runId, CancellationToken cancellationToken) =>
        Call<WorkflowRunCancelled>(api, HttpMethod.Post, WorkflowRoutes.Cancel(runId), cancellationToken);

    /// <inheritdoc />
    public Task<Result<WorkflowRerunStarted>> RerunWorkflowRun(Uri api, string runId, string fromNode, bool carryOn, CancellationToken cancellationToken) =>
        Call<WorkflowRerunStarted>(api, HttpMethod.Post, WorkflowRoutes.Rerun(runId), cancellationToken,
            new CallOptions(Content: Payload.From(new RerunRunBody(fromNode, carryOn), Json)));

    /// <inheritdoc />
    public Task<Result<WorkflowRunSeen>> MarkWorkflowRunSeen(Uri api, string runId, CancellationToken cancellationToken) =>
        Call<WorkflowRunSeen>(api, HttpMethod.Post, WorkflowRoutes.Seen(runId), cancellationToken);

    /// <inheritdoc />
    public Task<Result<Contracts.Notices.NoticesCleared>> ClearNotices(Uri api, IReadOnlyList<Contracts.Notices.ShownNotice> notices,
        CancellationToken cancellationToken) =>
        Call<Contracts.Notices.NoticesCleared>(api, HttpMethod.Post, SindriRoutes.NeedsYouNoticesClear, cancellationToken,
            new CallOptions(Content: Payload.From(new Contracts.Notices.ClearNoticesBody(notices), Json)));

    /// <inheritdoc />
    public Task<Result<AgentNodeControlled>> TakeOverAgentNode(Uri api, string runId, string node, int itemIndex, CancellationToken cancellationToken) =>
        Call<AgentNodeControlled>(api, HttpMethod.Post, WorkflowRoutes.TakeOver(runId, node), cancellationToken,
            new CallOptions(Content: Payload.From(new AgentNodeBody(itemIndex), Json)));

    /// <inheritdoc />
    public Task<Result<StepAnswered>> AnswerStep(Uri api, string runId, string node, AnswerStepBody answer, CancellationToken cancellationToken) =>
        Call<StepAnswered>(api, HttpMethod.Post, WorkflowRoutes.Answer(runId, node), cancellationToken, new CallOptions(Content: Payload.From(answer, Json)));

    /// <inheritdoc />
    public Task<Result<AgentNodeControlled>> HandBackAgentNode(Uri api, string runId, string node, int itemIndex, CancellationToken cancellationToken) =>
        Call<AgentNodeControlled>(api, HttpMethod.Post, WorkflowRoutes.HandBack(runId, node), cancellationToken,
            new CallOptions(Content: Payload.From(new AgentNodeBody(itemIndex), Json)));

    public Task<Result<WorkflowTemplateList>> WorkflowTemplates(Uri api, CancellationToken cancellationToken) =>
        Get<WorkflowTemplateList>(api, WorkflowRoutes.Templates(), cancellationToken);

    public Task<Result<WorkflowBlockList>> WorkflowBlocks(Uri api, CancellationToken cancellationToken) =>
        Get<WorkflowBlockList>(api, WorkflowRoutes.Blocks(), cancellationToken);

    /// <inheritdoc />
    public async Task<Result<WorkflowOpsApplied>> ApplyWorkflowOps(Uri api, string slug, int baseRevision, string opsJson, CancellationToken cancellationToken)
    {
        JsonElement ops;
        try
        {
            using var document = JsonDocument.Parse(opsJson);
            ops = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return SindriUiErrors.BadAnswer.With("the edits are not JSON");
        }

        var content = Payload.From(new ApplyWorkflowOpsBody(baseRevision, ops), Json);
        return await Call<WorkflowOpsApplied>(api, HttpMethod.Post, WorkflowRoutes.Ops(slug), cancellationToken, new CallOptions(Content: content)).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<Result<WorkflowOpsApplied>> ReplaceWorkflow(Uri api, string slug, int baseRevision, string specJson, CancellationToken cancellationToken)
    {
        JsonElement spec;
        try
        {
            using var document = JsonDocument.Parse(specJson);
            spec = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return SindriUiErrors.BadAnswer.With("the graph is not JSON");
        }

        var content = Payload.From(new ReplaceWorkflowBody(baseRevision, spec), Json);
        return await Call<WorkflowOpsApplied>(api, HttpMethod.Put, WorkflowRoutes.One(slug), cancellationToken, new CallOptions(Content: content)).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<Result<WorkflowActivated>> ActivateWorkflow(Uri api, string slug, CancellationToken cancellationToken) =>
        Call<WorkflowActivated>(api, HttpMethod.Post, WorkflowRoutes.Activate(slug), cancellationToken,
            new CallOptions(Content: Payload.From(new ActivateWorkflowBody(Revision: null), Json)));

    /// <inheritdoc />
    public Task<Result<WorkflowPaused>> PauseWorkflow(Uri api, string slug, CancellationToken cancellationToken) =>
        Call<WorkflowPaused>(api, HttpMethod.Post, WorkflowRoutes.Pause(slug), cancellationToken);

    /// <inheritdoc />
    public Task<Result<WorkflowArchived>> DeleteWorkflow(Uri api, string slug, CancellationToken cancellationToken) =>
        Call<WorkflowArchived>(api, HttpMethod.Delete, WorkflowRoutes.One(slug), cancellationToken);

    public Task<Result<WorkflowValidated>> ValidateWorkflow(Uri api, string slug, int? revision, CancellationToken cancellationToken) =>
        Call<WorkflowValidated>(api, HttpMethod.Post, WorkflowRoutes.Validate(), cancellationToken,
            new CallOptions(Content: Payload.From(new ValidateWorkflowBody(slug, revision, Spec: null), Json)));
}
