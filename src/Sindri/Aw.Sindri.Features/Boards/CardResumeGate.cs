using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Setup;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Asked before a card brings an ended agent back by itself: the repo's folder must be in the settings and usable, and a step's agent, which comes back with
/// its step's settings, must have a step Sindri can still read (issue 6752).
/// </summary>
internal sealed class CardResumeGate(IViewReader views, IApprovedProfile profiles, IWorkflowRunStore runs, IWorkflowStore workflows, IRepoCheckouts folders)
{
    private const string Unknown = "Sindri can't tell what settings this step's agent had, so it doesn't come back by itself. Your message waits. Take it back, or run the card's workflow again.";

    internal async ValueTask<Result<CardResumeHold?>> Blocks(LaunchRow last, CancellationToken cancellationToken)
    {
        var folder = await NoFolder(last, cancellationToken).ConfigureAwait(false);
        return folder.IsError || folder.Value is not null ? folder : await Settings(last, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<CardResumeHold?>> NoFolder(LaunchRow last, CancellationToken cancellationToken)
    {
        var approved = await profiles.Latest(cancellationToken).ConfigureAwait(false);
        var item = await views.Get<ItemRow>(ViewNames.Items, last.Item.Value, cancellationToken).ConfigureAwait(false);
        if (approved.IsError || item.IsError)
        {
            return approved.IsError ? approved.Error : item.Error;
        }

        var repos = approved.Value?.Profile.Repos;
        var repo = item.Value?.Repo ?? last.Repo;
        if (Missing(last, repo, repos) is { } name)
        {
            return Absent(name);
        }

        return Results.Success(Unusable(last, repo, repos));
    }

    // why: a start in a folder that isn't there fails three times before the message is given back (#6964), so nothing is asked
    private CardResumeHold? Unusable(LaunchRow last, RepoName? repo, IReadOnlyList<RepoEntry>? repos)
    {
        var path = ResumeChain.RepoOfFolder(last.Folder, repos) ?? repos?.FirstOrDefault(r => string.Equals(r.Name, repo?.Value, StringComparison.Ordinal))?.Path;
        if (path is null)
        {
            return null;
        }

        return At(path) ?? (Elsewhere(last.Folder, path, repos) is { } was ? LeftBehind(was) : null);
    }

    // why: a conversation is found only in the folder it began in, which a changed path in the settings no longer leads to
    private static string? Elsewhere(string? ran, string path, IReadOnlyList<RepoEntry>? repos) =>
        ran is not null && ResumeChain.RepoOfFolder(ran, repos) is null && !string.Equals(ran.TrimEnd('/'), path.TrimEnd('/'), StringComparison.Ordinal) ? ran : null;

    private CardResumeHold? LeftBehind(string folder) =>
        folders.Reach(folder) == FolderReach.Present
            ? null
            : Folder($"The folder {folder} where this agent worked is missing, so put it back and the agent comes back by itself. Your message waits.");

    private CardResumeHold? At(string path)
    {
        var reach = folders.Reach(path);
        if (reach == FolderReach.Present)
        {
            return null;
        }

        return Folder(reach == FolderReach.Gone
            ? $"The folder {path} is missing, so put it back or change the repo's path in Sindri's settings and the agent comes back by itself. Your message waits."
            : $"Sindri can't read the folder {path}, so let your user read it and the agent comes back by itself. Your message waits.");
    }

    private static CardResumeHold Folder(string note) => new(SindriErrors.LaunchRepoMissing.With(note), note);

    private static CardResumeHold Absent(string repo)
    {
        var note = $"The repo '{repo}' isn't in Sindri's settings, so the agent can't come back yet. Add it and the agent comes back by itself. Your message waits.";
        return new CardResumeHold(SindriErrors.LaunchRepoMissing.With(note), note);
    }

    // the repo's name when neither the settings nor the folder the agent ran in give a path for it
    private static string? Missing(LaunchRow last, RepoName? repo, IReadOnlyList<RepoEntry>? repos) =>
        repo is { } named && repos is not null && !repos.Any(r => string.Equals(r.Name, named.Value, StringComparison.Ordinal)) && ResumeChain.RepoOfFolder(last.Folder, repos) is null
            ? named.Value
            : null;

    private async ValueTask<Result<CardResumeHold?>> Settings(LaunchRow last, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        // why: the launch plan refuses a conversation it can't trace to its opening, so it is asked nothing and the card says why
        var whole = ResumeChain.StepRow(last, listed.Value).Whole;
        var (step, known) = ResumeChain.Origin(last, [.. listed.Value.Where(l => l.Item == last.Item)]);
        if (step is null)
        {
            return known && whole ? Results.Success<CardResumeHold?>(value: null) : Hold(Unknown);
        }

        return await Written(step.Step, cancellationToken).ConfigureAwait(false) is { } config
            ? await Lacking(config, cancellationToken).ConfigureAwait(false)
            : Hold(Unknown);
    }

    // why: a repo the step needs can be put back, so nothing is asked until then and the card says which
    private async ValueTask<Result<CardResumeHold?>> Lacking(JsonObject written, CancellationToken cancellationToken)
    {
        var approved = await profiles.Latest(cancellationToken).ConfigureAwait(false);
        if (approved.IsError)
        {
            return approved.Error;
        }

        var config = RunAgentConfig.Parse(written);
        if (config.IsError || approved.Value?.Profile.Repos is not { } repos)
        {
            return Results.Success<CardResumeHold?>(value: null);
        }

        var missing = config.Value.ReadOnlyRepos.Prepend(config.Value.Repo)
            .FirstOrDefault(name => !name.Contains("${", StringComparison.Ordinal) && !repos.Any(r => string.Equals(r.Name, name, StringComparison.Ordinal)));
        if (missing is not null)
        {
            return Absent(missing);
        }

        var unusable = config.Value.ReadOnlyRepos.Prepend(config.Value.Repo)
            .Select(name => repos.FirstOrDefault(r => string.Equals(r.Name, name, StringComparison.Ordinal)) is { } named ? At(named.Path) : null)
            .FirstOrDefault(static hold => hold is not null);
        return Results.Success(unusable);
    }

    // what the run's own revision still says the step's run_agent node was, or null: a resume takes its settings from it
    private async ValueTask<JsonObject?> Written(LaunchStep step, CancellationToken cancellationToken)
    {
        if (step.Node is not { } node || !WorkflowRunId.TryFrom(step.Run ?? string.Empty, out var id))
        {
            return null;
        }

        var run = await runs.Get(id, cancellationToken).ConfigureAwait(false);
        if (run.IsError)
        {
            return null;
        }

        var revision = await workflows.GetRevision(run.Value.WorkflowId, run.Value.Revision, cancellationToken).ConfigureAwait(false);
        return revision.IsError ? null : revision.Value.Spec.Nodes.FirstOrDefault(n => string.Equals(n.Id.Value, node, StringComparison.Ordinal) && string.Equals(n.Type, "run_agent", StringComparison.Ordinal))?.Config;
    }

    private static CardResumeHold Hold(string note) => new(SindriErrors.WakeAgentUnreachable.With(note), note);
}
