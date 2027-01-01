using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Launching;

/// <summary><see cref="ILaunchTakeovers"/> from the launches view, the ledger, the settings and the disk.</summary>
internal sealed class LaunchTakeovers(IViewReader views, IGraphLaunchRuns runs, IApprovedProfile profile, IRepoCheckouts folders) : ILaunchTakeovers
{
    public async ValueTask<Result<LaunchTakeover>> Of(LaunchId from, BoardCardId? card, ItemId item, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        var owner = listed.IsError ? listed.Error : await runs.CardOf(from, cancellationToken).ConfigureAwait(false);
        if (owner.IsError)
        {
            return owner.Error;
        }

        if (listed.Value.FirstOrDefault(l => l.Id == from) is not { StartedProcess: true } old)
        {
            return Refused($"Sindri knows no agent {from.Value} that ran");
        }

        if (Foreign(old, listed.Value, (Asks: card, Has: owner.Value), item) is { } why)
        {
            return Refused(why);
        }

        var path = await RepoPath(old, cancellationToken).ConfigureAwait(false);
        return path.IsError ? path.Error : Place(old, path.Value);
    }

    private static string? Foreign(LaunchRow old, IReadOnlyList<LaunchRow> launches, (BoardCardId? Asks, BoardCardId? Has) card, ItemId item)
    {
        if (ResumeChain.OfAStep(old, launches))
        {
            return "The earlier agent is a workflow step's, and only its own run can switch it";
        }

        if (card.Has is null || card.Asks is null)
        {
            return "Sindri didn't start the earlier agent for this card";
        }

        return card.Has != card.Asks ? "The earlier agent is another card's"
            : old.Item != item ? "The earlier agent worked on another work item"
            : null;
    }

    // the path of the work item's repo in the settings, else of the repo whose worktree the folder is
    private async ValueTask<Result<string?>> RepoPath(LaunchRow old, CancellationToken cancellationToken)
    {
        var approved = await profile.Latest(cancellationToken).ConfigureAwait(false);
        var item = await views.Get<ItemRow>(ViewNames.Items, old.Item.Value, cancellationToken).ConfigureAwait(false);
        if (approved.IsError || item.IsError)
        {
            return approved.IsError ? approved.Error : item.Error;
        }

        var repos = approved.Value?.Profile.Repos;
        var named = item.Value?.Repo ?? old.Repo;
        return Results.Success(named is { } repo
            ? repos?.FirstOrDefault(r => string.Equals(r.Name, repo.Value, StringComparison.Ordinal))?.Path
            : ResumeChain.RepoOfFolder(old.Folder, repos));
    }

    private Result<LaunchTakeover> Place(LaunchRow old, string? path)
    {
        if (path is null)
        {
            return Refused("The repo of the earlier agent isn't in Sindri's settings");
        }

        // why: an open in the main checkout would get a new worktree, so the work of the earlier agent would not be there
        var folder = LaunchFolders.Of(path, old.Id, old.Folder, old.Sandbox is not null).TrimEnd('/');
        var repo = path.TrimEnd('/');
        if (string.Equals(folder, repo, StringComparison.Ordinal))
        {
            return Refused($"The earlier agent worked in the main checkout {repo}, where no new agent starts");
        }

        if (!folder.StartsWith(repo + "/.claude/worktrees/", StringComparison.Ordinal))
        {
            return Refused($"The earlier agent worked in another repo: {folder} is no worktree of {repo}");
        }

        return folders.Reach(folder) == FolderReach.Present
            ? new LaunchTakeover(old, path, folder)
            : Refused($"The folder {folder} where the earlier agent worked is gone, or Sindri can't read it");
    }

    internal static Error Refused(string why) => SindriErrors.LaunchRepoMissing.With(why + ", so no other agent takes its place; nothing was started");
}
