using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Failures;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Rerun;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.GetStepMessage;

/// <summary>What an agent step of a run said last, from its own conversation (issue 6762). The conversation is the one Sindri recorded for the step's launch, never one the step's output names.</summary>
/// <param name="runs">The runs and their steps.</param>
/// <param name="workflows">Says which steps are agent steps.</param>
/// <param name="views">The launches.</param>
/// <param name="conversations">Reads a conversation.</param>
/// <param name="folders">Compares the conversation's folder with the step's.</param>
/// <param name="callers">The caller: a session reads the steps of its own repo only, a person and the Mate read all.</param>
internal sealed class GetStepMessageService(IWorkflowRunStore runs, IWorkflowStore workflows, IViewReader views, IAgentConversations conversations, IWorkFolders folders, ICallerContextAccessor callers) : IService<GetStepMessageRequest, GetStepMessageResponse>
{
    private const int MostReruns = 50;

    private static readonly HashSet<string> _agentTypes = new(["run_agent", "run_skill"], StringComparer.Ordinal);

    private static readonly GetStepMessageResponse _none = new(StepMessageStates.None);

    public async ValueTask<Result<GetStepMessageResponse>> Handle(GetStepMessageRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var run = await runs.Get(request.Run, cancellationToken).ConfigureAwait(false);
        if (run.IsError)
        {
            return run.Error;
        }

        var rows = await runs.NodeRuns(request.Run, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        // no revision: nothing says which steps are agent steps
        var revision = await workflows.GetRevision(run.Value.WorkflowId, run.Value.Revision, cancellationToken).ConfigureAwait(false);
        return revision.IsError ? _none : await Answer(request, run.Value, rows.Value, revision.Value.Spec, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<GetStepMessageResponse>> Answer(GetStepMessageRequest request, WorkflowRun run, IReadOnlyList<NodeRun> rows, GraphSpec spec, CancellationToken cancellationToken)
    {
        var agents = spec.Nodes.Where(static n => _agentTypes.Contains(n.Type)).ToDictionary(static n => n.Id, StepTitle.Of);
        var steps = rows.Where(r => agents.ContainsKey(r.NodeId) && IsAsked(request, r)).ToList();
        var step = steps.Where(static r => r.Status is NodeRunStatus.Succeeded or NodeRunStatus.Failed or NodeRunStatus.Cancelled).MaxBy(static r => r.EndedAt ?? DateTimeOffset.MinValue);
        if (step is not null)
        {
            return await Read(run, spec, step, agents[step.NodeId], cancellationToken).ConfigureAwait(false);
        }

        return steps.Exists(static r => r.Status is NodeRunStatus.Running or NodeRunStatus.Waiting) ? new GetStepMessageResponse(StepMessageStates.Running) : _none;
    }

    private static bool IsAsked(GetStepMessageRequest request, NodeRun row) => request.Node is not { } node || (row.NodeId == node && row.ItemIndex == request.Item);

    private async ValueTask<Result<GetStepMessageResponse>> Read(WorkflowRun run, GraphSpec spec, NodeRun step, string title, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var ran = await RanIn(run, spec, step.NodeId, cancellationToken).ConfigureAwait(false);

        // why: a step that went on with another agent, or that a timer brought back, has more than one launch; the newest had the last word
        var launch = listed.Value.Where(l => l.StartedProcess && IsOf(l, ran, step)).MaxBy(static l => (l.RequestedAt, l.Sequence));
        if (Refusal(RepoOf(step) ?? launch?.Repo?.Value) is { } refused)
        {
            return refused;
        }

        return await Said(new GetStepMessageResponse(StepMessageStates.Unrecorded, step.NodeId, step.ItemIndex, title), launch, step.StartedAt, cancellationToken).ConfigureAwait(false);
    }

    // why: a session id alone does not say whose conversation it is. One counts as the step's only when it began in the step's own work folder after the step started; what a transcript doesn't say counts as no
    private async ValueTask<GetStepMessageResponse> Said(GetStepMessageResponse unrecorded, LaunchRow? launch, DateTimeOffset? started, CancellationToken cancellationToken)
    {
        if (launch is not { ResumableId: { } session, Folder: { } folder, Target: var agent })
        {
            return unrecorded;
        }

        if (await conversations.Read(session.Value, agent, cancellationToken).ConfigureAwait(false) is not { } conversation)
        {
            return unrecorded with { State = StepMessageStates.Missing };
        }

        if (conversation.Folder is not { } began || !folders.Same(folder, began) || !(conversation.BeganAt >= started))
        {
            return unrecorded;
        }

        return conversation.Text is { Length: > 0 } text
            ? unrecorded with { State = StepMessageStates.Said, Text = text, Cut = text.Length > IAgentLastMessage.MaxCharacters }
            : unrecorded with { State = StepMessageStates.Missing };
    }

    // The run whose agent did the step: a re-run copies the steps before the chosen one from its source, which may be a re-run too.
    private async ValueTask<WorkflowRunId> RanIn(WorkflowRun run, GraphSpec spec, NodeId node, CancellationToken cancellationToken)
    {
        var at = run;
        for (var i = 0; i < MostReruns; i++)
        {
            if (RestoredSteps.Source(at) is not { } source || !(await RestoredSteps.Of(runs, at, spec, cancellationToken).ConfigureAwait(false)).Contains(node))
            {
                break;
            }

            var earlier = await runs.Get(source, cancellationToken).ConfigureAwait(false);
            if (earlier.IsError)
            {
                return source;
            }

            at = earlier.Value;
        }

        return at.Id;
    }

    private static bool IsOf(LaunchRow launch, WorkflowRunId run, NodeRun step) =>
        string.Equals(launch.Step.Run, run.Value, StringComparison.Ordinal) && string.Equals(launch.Step.Node, step.NodeId.Value, StringComparison.Ordinal) && launch.Step.LoopItem == step.ItemIndex;

    // A step whose repo nobody can tell is not shown to a session either.
    private Error? Refusal(string? repo) =>
        callers.Current switch
        {
            null => SindriErrors.AuthRefused.With("a step's last message needs a caller"),
            { Class: CallerClass.Session, IsMate: false } session when repo is null || !string.Equals(session.Repo?.Value, repo, StringComparison.Ordinal)
                => SindriErrors.AuthRefused.With("that step did not work in this session's repo"),
            _ => null,
        };

    // The repo the step's agent was started in, as Sindri recorded the step's config.
    private static string? RepoOf(NodeRun step)
    {
        try
        {
            return JsonNode.Parse(step.Input ?? "null") is JsonObject config && config["repo"] is JsonValue repo && repo.TryGetValue<string>(out var name) ? name : null;
        }
        catch (JsonException)   // boundary: a config cut at the size limit stops mid-value
        {
            return null;
        }
    }
}
