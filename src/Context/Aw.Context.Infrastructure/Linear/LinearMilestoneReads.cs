using Aw.Context.Core;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Kernel;

namespace Aw.Context.Infrastructure.Linear;

internal sealed class LinearMilestoneReads(LinearSources linear) : ILinearMilestoneReads
{
    public async ValueTask<Result<LinearMilestoneView?>> Milestone(LinearSettings settings, ExternalId milestoneId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var data = await linear.QueryById(settings, "LiveProjectMilestone", milestoneId.Value, new LinearLiveMilestoneData(), cancellationToken).ConfigureAwait(false);
        return data.IsError ? data.Error : Build(settings, milestoneId, data.Value.ProjectMilestone);
    }

    private static Result<LinearMilestoneView?> Build(LinearSettings settings, ExternalId milestoneId, LinearLiveMilestone? milestone) =>
        milestone is not { Project: { } project } ? Results.Success<LinearMilestoneView?>(value: null)
        : LinearExternalIds.Of(milestone.Id) is not { } id ? ContextErrors.LinearUnexpectedReply.With($"Linear answered milestone {milestoneId.Value} without a usable id.")
        : settings.Teams.Count == 0 || (project.Teams?.Nodes ?? []).Any(t => settings.Teams.Contains(t.Key, StringComparer.Ordinal))
            ? Results.Success<LinearMilestoneView?>(new LinearMilestoneView(id, milestone.Name, project.Name, [.. (milestone.Issues?.Nodes ?? []).Where(i => Listed(settings, i)).Select(ToIssue).OfType<LinearMilestoneIssue>()], milestone.TargetDate) { ProjectUrl = project.Url, HasMoreIssues = milestone.Issues?.PageInfo?.HasNextPage == true })
            : Results.Success<LinearMilestoneView?>(value: null);

    // why: a project can belong to several teams, so each issue's own team is checked too
    private static bool Listed(LinearSettings settings, LinearLiveMilestoneIssue node) =>
        settings.Teams.Count == 0 || (node.Team?.Key is { } key && settings.Teams.Contains(key, StringComparer.Ordinal));

    private static LinearMilestoneIssue? ToIssue(LinearLiveMilestoneIssue node) =>
        LinearExternalIds.Of(node.Id) is not null && LinearIssueKey.Parse(node.Identifier) is { IsSuccess: true } key
            ? new LinearMilestoneIssue(key.Value, node.Title, node.State?.Name ?? string.Empty, node.State?.Type)
            : null;
}
