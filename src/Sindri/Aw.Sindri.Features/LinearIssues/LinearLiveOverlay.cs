using Aw.Context.Core.Linear;
using Aw.Sindri.Core.Linear;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>A stored issue with the fields Linear has now laid over it, for an edit's answer while the store is behind; the names come from the stored issue, then the team's lookups.</summary>
internal static class LinearLiveOverlay
{
    /// <summary>The overlaid issue.</summary>
    /// <param name="stored">The issue as the store serves it.</param>
    /// <param name="live">The issue as Linear has it now.</param>
    /// <param name="team">The team's lookups, or null when they couldn't be read.</param>
    /// <returns>The issue.</returns>
    public static GetLinearIssueResponse On(GetLinearIssueResponse stored, LinearIssueView live, LinearLookupsResponse? team) => stored with
    {
        Title = live.Title,
        Description = live.Description ?? string.Empty,
        State = StateOf(stored, live, team),
        Priority = live.Priority,
        Assignee = AssigneeOf(stored, live, team),
        Project = ProjectOf(stored, live),
        Cycle = CycleOf(stored, live, team),
        Labels = [.. live.LabelIds.Select(id => LabelOf(stored, id.Value, team))],
        UpdatedAt = live.UpdatedAt,
    };

    private static LinearPersonView? AssigneeOf(GetLinearIssueResponse stored, LinearIssueView live, LinearLookupsResponse? team) =>
        live.AssigneeId is not { } who ? null
            : stored.Assignee is { } known && known.Id == who.Value ? known
            : new LinearPersonView(who.Value, team?.Members.FirstOrDefault(m => m.Uuid == who.Value)?.Name ?? who.Value);

    private static LinearCycleView? CycleOf(GetLinearIssueResponse stored, LinearIssueView live, LinearLookupsResponse? team) =>
        live.CycleId is not { } cycle ? null
            : stored.Cycle is { } known && known.Id == cycle.Value ? known
            : team?.Cycles.Where(c => c.Uuid == cycle.Value).Select(static c => new LinearCycleView(c.Uuid, c.Number, c.Name)).FirstOrDefault();

    private static LinearNamedView? ProjectOf(GetLinearIssueResponse stored, LinearIssueView live) =>
        live.ProjectId is not { } project ? null : stored.Project is { } known && known.Id == project.Value ? known : new LinearNamedView(project.Value, project.Value);

    private static LinearStateView StateOf(GetLinearIssueResponse stored, LinearIssueView live, LinearLookupsResponse? team) =>
        team?.States.FirstOrDefault(s => s.Uuid == live.StateId.Value) is { } state ? new LinearStateView(state.Uuid, state.Name, state.Type) : new LinearStateView(live.StateId.Value, live.StateName, stored.State.Type);

    private static LinearLabelView LabelOf(GetLinearIssueResponse stored, string id, LinearLookupsResponse? team) =>
        stored.Labels.FirstOrDefault(l => l.Id == id)
        ?? team?.Labels.Where(l => l.Uuid == id).Select(static l => new LinearLabelView(l.Uuid, l.Name, l.Color)).FirstOrDefault()
        ?? new LinearLabelView(id, id, Color: null);
}
