using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Core.Profile;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>Resolves profile triage destinations and dispatches workflow runs or Triage board card intake for <see cref="ActLinearTriageService"/>.</summary>
internal sealed class LinearTriageDispatcher(
    LinearTriageWorkflowStarter starter,
    IApprovedProfile profiles,
    ITriageBoardIntake boardIntake)
{
    internal async ValueTask<(string Slug, string? Repo, string? BoardId)> LoadStartConfig(LinearTeamView team, string? repoOverride, CancellationToken cancellationToken)
    {
        var loaded = await profiles.Latest(cancellationToken).ConfigureAwait(false);
        var profile = loaded.IsSuccess ? loaded.Value?.Profile : null;
        var triage = profile?.Boards?.Triage;
        var slug = triage?.EffectiveWorkflowSlug ?? BoardTriageSettings.DefaultWorkflowSlug;
        return (slug, PickRepo(triage, profile, team, repoOverride), triage?.Board);
    }

    internal ValueTask<Result<(string? RunId, string Status)>> StartWorkflow(string slug, string payloadJson, string actor, CancellationToken cancellationToken) =>
        starter.StartActive(slug, payloadJson, actor, cancellationToken);

    internal async ValueTask<Result<TriageBoardCardAdded>> SendToBoard(LinearIssueRowView row, string? repoOverride, CancellationToken cancellationToken)
    {
        var (_, repo, _) = await LoadStartConfig(row.Team, repoOverride, cancellationToken).ConfigureAwait(false);
        return await boardIntake.AddIssue(new TriageBoardIssue(row.Key, row.Record, row.Title, row.Url, repo), cancellationToken).ConfigureAwait(false);
    }

    private static string? PickRepo(BoardTriageSettings? triage, SindriProfile? profile, LinearTeamView team, string? repoOverride)
    {
        if (!string.IsNullOrWhiteSpace(repoOverride))
        {
            return repoOverride.Trim();
        }

        string[] repos = profile?.Repos is { } list ? [.. list.Select(static r => r.Name)] : [];
        return OnCallIntakeRules.ResolveRepo(triage, team.Id, team.Key, repos);
    }
}
