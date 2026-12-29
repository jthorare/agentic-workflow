using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Launching;

/// <summary>Turns a request into the launcher's input (UI spec E-1): the attended launch of the request's agent in the item's repo checkout.</summary>
/// <param name="reader">Reads the item.</param>
/// <param name="profile">The profile, which names each repo's path and each agent's daily budget.</param>
/// <param name="spend">What each agent has spent today, for the budget re-check (screens spec E-28).</param>
/// <param name="launches">The 'launches' view, for the session a resume addresses.</param>
/// <param name="takeovers">Where an open works that takes over from an earlier agent of its card.</param>
/// <param name="steps">Rebuilds a step's launch; with none, a step's agent is not resumed.</param>
/// <param name="efforts">Reads a launch's recorded effort from the ledger, so a resume keeps it.</param>
internal sealed class LaunchPlans(IViewReader reader, IApprovedProfile profile, ILaunchSpend spend, ILaunchViews launches, ILaunchTakeovers takeovers, IStepResumes? steps = null, ILaunchEfforts? efforts = null)
{
    private static string? RepoPath(RepoName? repo, IReadOnlyList<RepoEntry>? repos) =>
        repo is { } named ? repos?.FirstOrDefault(r => string.Equals(r.Name, named.Value, StringComparison.Ordinal))?.Path : null;

    private async ValueTask<Error?> Budget(AgentId target, AgentSettings? agents, CancellationToken cancellationToken)
    {
        var spent = await spend.Today(target, cancellationToken).ConfigureAwait(false);
        return spent.IsError ? spent.Error : LaunchBudgets.Refusal(LaunchBudgets.Of(agents, target, spent.Value), target);
    }

    /// <summary>Builds the launch.</summary>
    /// <param name="pending">The request.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The launch, or SND-LAUNCH-004 when the item's repo has no path in the profile.</returns>
    public async ValueTask<Result<LaunchRequest>> Build(PendingLaunch pending, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pending);
        var request = pending.Request;
        var item = await reader.Get<ItemRow>(ViewNames.Items, request.Item.Value, cancellationToken).ConfigureAwait(false);
        if (item.IsError)
        {
            return item.Error;
        }

        var approved = await profile.Latest(cancellationToken).ConfigureAwait(false);
        if (approved.IsError)
        {
            return approved.Error;
        }

        if (request.Mode != LaunchMode.Attach && await Budget(request.Target, approved.Value?.Profile.Agents, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;   // the spend moved since the open (E-28): an attach starts no process, so only a start is held to it
        }

        var (ended, again) = await Earlier(request, cancellationToken).ConfigureAwait(false);
        if (again is { } asStep)
        {
            return asStep;
        }

        var path = PathOf(ended, item.Value, approved.Value?.Profile.Repos);
        if (path is null)
        {
            return SindriErrors.LaunchRepoMissing.With($"{request.Item.Value} has no repo with a path in the profile (fix: add the repo to repos)");
        }

        var endedEffort = await EndedEffort(request, ended, cancellationToken).ConfigureAwait(false);
        return endedEffort.IsError ? endedEffort.Error : AsOpened(request, ended, path, endedEffort.Value);
    }

    private ValueTask<Result<string?>> EndedEffort(Core.Events.ItemOpenRequested request, LaunchRow? ended, CancellationToken cancellationToken) =>
        ended is null || request.Effort is not null || efforts is null
            ? ValueTask.FromResult(Results.Success<string?>(value: null))
            : efforts.Of(ended.Id, cancellationToken);

    // the ended launch a resume goes on with and, when that conversation is a step's, the launch for it
    private async ValueTask<(LaunchRow? Ended, Result<LaunchRequest>? AsStep)> Earlier(Core.Events.ItemOpenRequested request, CancellationToken cancellationToken)
    {
        if (request.Mode != LaunchMode.Resume)
        {
            return (null, request.TakesOverFrom is { } from ? await TakenOver(request, from, cancellationToken).ConfigureAwait(false) : null);
        }

        var history = await launches.ForItem(request.Item, cancellationToken).ConfigureAwait(false);
        if (history.IsError)
        {
            return (null, (Result<LaunchRequest>)history.Error);   // why: read as 'no session', one failed read would give the conversation up for good
        }

        if (Ended(request, history.Value) is not { } ended)
        {
            return (null, null);
        }

        var (step, known) = ResumeChain.Origin(ended, history.Value);
        return step is null && known
            ? (ended, null)
            : (ended, await StepAgain(request, ended, step, cancellationToken).ConfigureAwait(false));
    }

    // why: the new agent goes on in the folder and branch of the one that was stopped, never in its conversation (issue 5696)
    private async ValueTask<Result<LaunchRequest>> TakenOver(Core.Events.ItemOpenRequested request, LaunchId from, CancellationToken cancellationToken)
    {
        var place = await takeovers.Of(from, request.Card, request.Item, cancellationToken).ConfigureAwait(false);
        if (place.IsError)
        {
            return place.Error;
        }

        return place.Value.Old.Live
            ? LaunchTakeovers.Refused("The earlier agent still runs")
            : Opened(request, place.Value.RepoPath, place.Value.Folder, session: null);
    }

    private static Result<LaunchRequest> AsOpened(Core.Events.ItemOpenRequested request, LaunchRow? ended, string path, string? endedEffort)
    {
        var resume = ResumeFor(request, ended, path);
        return resume.IsError ? resume.Error : Opened(request, path, resume.Value.Folder, resume.Value.Session, (request.Model ?? ended?.Model, request.Effort ?? endedEffort));
    }

    private static LaunchRequest Opened(Core.Events.ItemOpenRequested request, string path, string? folder, SessionId? session, (string? Model, string? Effort) pick = default) =>
        new(request.Launch, request.Item, request.Target, request.Mode, Attended: true, path, Instance: null, folder, Step: null, Run: null, session) { Opening = Opening(request), CardFile = request.CardFile, ColumnBrief = request.ColumnBrief, Instructions = Instructions(request), NoViewer = request.NoViewer, Model = pick.Model ?? request.Model, Effort = pick.Effort ?? request.Effort };

    private static string? Instructions(Core.Events.ItemOpenRequested request) => request.CardFile is null ? null : request.Brief;

    // what a new session is told first: a card's agent its instructions, then the card. With the card beside it, what is said goes alone
    internal static string? Opening(Core.Events.ItemOpenRequested request) =>
        request.CardFile is null && request.Brief is { Length: > 0 } brief ? brief + " " + request.Say : request.Say;

    private static LaunchRow? Ended(Core.Events.ItemOpenRequested request, IReadOnlyList<LaunchRow> history) =>
        request.Resumes is { } from ? history.FirstOrDefault(row => row.Id == from)   // a wake names the conversation: never the item's newest one instead
            : LaunchRules.ResumeCandidate(history.Where(row => row.Target == request.Target));

    // why: a step's agent comes back as the launch its step made
    private async ValueTask<Result<LaunchRequest>> StepAgain(Core.Events.ItemOpenRequested request, LaunchRow ended, LaunchRow? step, CancellationToken cancellationToken)
    {
        if (step is null || steps is null || ended.ResumableId is not { } session)
        {
            return SindriErrors.WakeAgentUnreachable.With("Sindri can't tell what settings this agent had, so it can't come back. Run its step again, or open the item again.");
        }

        var again = await steps.Rebuild(step, request.Launch, session, cancellationToken).ConfigureAwait(false);
        if (again.IsSuccess && ended.Folder is { } was && again.Value.Worktree is { } now && !string.Equals(was, now, StringComparison.Ordinal))
        {
            // why: the step's folder is made from the repo's path in the settings; a moved path is no lost conversation
            return SindriErrors.LaunchRepoMissing.With($"This step's agent worked in '{was}', and the repo's path in Sindri's settings now leads to another folder. Put the path back.");
        }

        return again.IsError ? again.Error : again.Value with { Item = request.Item, Opening = Opening(request), CardFile = request.CardFile, Instructions = Instructions(request), NoViewer = request.NoViewer, KeepsStepTime = request.ForMessage };
    }

    /// <summary>The session a resume addresses (nulls for any other mode): the newest ended session of the picked agent that has an id, while none of that agent's sessions runs (the same rule the open was admitted by), and the worktree its conversation began in (null for the checkout).</summary>
    private static Result<(SessionId? Session, string? Folder)> ResumeFor(Core.Events.ItemOpenRequested request, LaunchRow? ended, string repoPath)
    {
        if (request.Mode != LaunchMode.Resume)
        {
            return (null, null);
        }

        if (ended?.ResumableId is not { } found)
        {
            return SindriErrors.LaunchNoSession.With("the item has no ended session of this agent to resume, or one still runs (fix: attach to it, or open the item again)");   // the open was admitted on an older view: never start a fresh session in the name of a resume
        }

        var folder = ended.Folder is null && StepOf(ended) is { } step ? RunAgentLaunches.WorktreeFor(step, repoPath) : LaunchFolders.Of(repoPath, ended.Id, ended.Folder, ended.Sandbox is not null);
        return (found, string.Equals(folder.TrimEnd('/'), repoPath.TrimEnd('/'), StringComparison.Ordinal) ? null : folder);
    }

    // why: a step works in the repo its node names, which need not be the item's, and a run without an item has none at all. A resume of its conversation
    // belongs to no step any more, so the repo comes from the folder whoever recorded it (issue 6752)
    private static string? PathOf(LaunchRow? ended, ItemRow? item, IReadOnlyList<RepoEntry>? repos) =>
        ResumeChain.RepoOfFolder(ended?.Folder, repos) ?? RepoPath(item?.Repo, repos);

    private static NodeRunAddress? StepOf(LaunchRow launch) =>
        launch.Step is { Run: { } run, Node: { } node } ? NodeRunAddress.Of(WorkflowRunId.From(run), NodeId.From(node), launch.Step.LoopItem) : null;
}
