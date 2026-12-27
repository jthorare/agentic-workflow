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
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Asked before a card brings an ended agent back by itself: the repo's folder must be in the settings, and a step's agent must have had no limits
/// that the resume would drop (it is started without the step's policy), so a step Sindri can't read is held too (issue 6752).
/// </summary>
internal sealed class CardResumeGate(IViewReader views, IApprovedProfile profiles, IWorkflowRunStore runs, IWorkflowStore workflows)
{
    private const string Unknown = "Sindri can't tell what limits this step's agent had, so it doesn't come back by itself. Your message waits. Take it back, or run the card's workflow again.";

    private const string Limited = "This step limits what its agent may do, so it doesn't come back by itself. Your message waits. Take it back, or run the card's workflow again.";

    internal async ValueTask<Result<CardResumeHold?>> Blocks(LaunchRow last, CancellationToken cancellationToken)
    {
        var folder = await NoFolder(last, cancellationToken).ConfigureAwait(false);
        return folder.IsError || folder.Value is not null ? folder : await Limits(last, cancellationToken).ConfigureAwait(false);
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
        if (Missing(last, item.Value?.Repo ?? last.Repo, repos) is not { } name)
        {
            return Results.Success<CardResumeHold?>(value: null);
        }

        var note = $"The repo '{name}' isn't in Sindri's settings, so the agent can't come back yet. Add it and the agent comes back by itself. Your message waits.";
        return new CardResumeHold(SindriErrors.LaunchRepoMissing.With(note), note);
    }

    // the repo's name when neither the settings nor the folder the agent ran in give a path for it
    private static string? Missing(LaunchRow last, RepoName? repo, IReadOnlyList<RepoEntry>? repos) =>
        repo is { } named && repos is not null && !repos.Any(r => string.Equals(r.Name, named.Value, StringComparison.Ordinal)) && ResumeChain.RepoOfFolder(last.Folder, repos) is null
            ? named.Value
            : null;

    private async ValueTask<Result<CardResumeHold?>> Limits(LaunchRow last, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var (step, whole) = ResumeChain.StepRow(last, listed.Value);
        if (step is null)
        {
            return whole ? Results.Success<CardResumeHold?>(value: null) : Hold(Unknown);
        }

        var limited = await AuthorLimited(step.Step, cancellationToken).ConfigureAwait(false);
        if (limited is not { } some)
        {
            return Hold(Unknown);
        }

        return some ? Hold(Limited) : Results.Success<CardResumeHold?>(value: null);
    }

    // whether the author limited the run_agent node, as the run's own revision has it; null when that can't be read
    private async ValueTask<bool?> AuthorLimited(LaunchStep step, CancellationToken cancellationToken)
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
        var found = revision.IsError ? null : revision.Value.Spec.Nodes.FirstOrDefault(n => string.Equals(n.Id.Value, node, StringComparison.Ordinal));
        if (found is null || !string.Equals(found.Type, "run_agent", StringComparison.Ordinal))
        {
            return null;
        }

        // why: defaults every step has don't count, a Resume by hand drops those too; a rule the author wrote does
        var config = RunAgentConfig.Parse(found.Config);
        return config.IsError ? null : AuthorWrote(found.Config, config.Value);
    }

    private static bool AuthorWrote(JsonObject written, RunAgentConfig config) =>
        config.ReadOnlyRepos.Count > 0 || (written.ContainsKey("allowPush") && !config.AllowPush);

    private static CardResumeHold Hold(string note) => new(SindriErrors.WakeAgentUnreachable.With(note), note);
}
