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
internal sealed class LaunchPlans(IViewReader reader, IApprovedProfile profile, ILaunchSpend spend, ILaunchViews launches)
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

        var ended = await Ended(request, cancellationToken).ConfigureAwait(false);
        var path = PathOf(ended, item.Value, approved.Value?.Profile.Repos);
        if (path is null)
        {
            return SindriErrors.LaunchRepoMissing.With($"{request.Item.Value} has no repo with a path in the profile (fix: add the repo to repos)");
        }

        var resume = ResumeFor(request, ended, path);
        if (resume.IsError)
        {
            return resume.Error;
        }

        var refs = await RefsOf(request, ended, cancellationToken).ConfigureAwait(false);
        if (refs.IsError)
        {
            return refs.Error;
        }

        return new LaunchRequest(request.Launch, request.Item, request.Target, request.Mode, Attended: true, path, Instance: null, resume.Value.Folder, Step: null, Run: null, resume.Value.Session) { RefsOf = refs.Value, Opening = Opening(request), CardFile = request.CardFile, Instructions = Instructions(request), NoViewer = request.NoViewer };
    }

    private static string? Instructions(Core.Events.ItemOpenRequested request) => request.CardFile is null ? null : request.Brief;

    // what a new session is told first: a card's agent its instructions, then the card. With the card beside it, what is said goes alone
    private static string? Opening(Core.Events.ItemOpenRequested request) =>
        request.CardFile is null && request.Brief is { Length: > 0 } brief ? brief + " " + request.Say : request.Say;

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

    private async ValueTask<LaunchRow?> Ended(Core.Events.ItemOpenRequested request, CancellationToken cancellationToken)
    {
        if (request.Mode != LaunchMode.Resume)
        {
            return null;
        }

        var history = await launches.ForItem(request.Item, cancellationToken).ConfigureAwait(false);
        return history.IsError ? null
            : request.Resumes is { } from ? history.Value.FirstOrDefault(row => row.Id == from)   // a wake names the conversation: never the item's newest one instead
            : LaunchRules.ResumeCandidate(history.Value.Where(row => row.Target == request.Target));
    }

    // why: a step works in the repo its node names, which need not be the item's, and a run without an item has none at all. A resume of its conversation
    // belongs to no step any more, so the repo comes from the folder whoever recorded it (issue 6752)
    private static string? PathOf(LaunchRow? ended, ItemRow? item, IReadOnlyList<RepoEntry>? repos) =>
        ResumeChain.RepoOfFolder(ended?.Folder, repos) ?? RepoPath(item?.Repo, repos);

    // why: the resumed agent's refs are the step's, or it can't commit on the step's branch
    private async ValueTask<Result<NodeRunAddress?>> RefsOf(Core.Events.ItemOpenRequested request, LaunchRow? ended, CancellationToken cancellationToken)
    {
        if (ended is null)
        {
            return Results.Success<NodeRunAddress?>(value: null);
        }

        var history = await launches.ForItem(request.Item, cancellationToken).ConfigureAwait(false);
        return history.IsError ? history.Error : Results.Success(ResumeChain.StepRow(ended, history.Value).Step is { } step ? StepOf(step) : null);
    }

    private static NodeRunAddress? StepOf(LaunchRow launch) =>
        launch.Step is { Run: { } run, Node: { } node } ? NodeRunAddress.Of(WorkflowRunId.From(run), NodeId.From(node), launch.Step.LoopItem) : null;
}
