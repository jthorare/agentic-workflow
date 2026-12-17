using System.Globalization;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Projects;
using Aw.Kernel;
using Aw.Sindri.Core.Linear;

namespace Aw.Sindri.Features.LinearSideFacts;

/// <content>The choices of every picked team at once (issue 5257), and the option records both lookups answer with.</content>
internal sealed partial class ContextLinearSideFacts
{
    public async ValueTask<Result<LinearWorkspaceLookupsResponse>> WorkspaceLookups(CancellationToken cancellationToken)
    {
        var scope = await Scope(cancellationToken).ConfigureAwait(false);
        if (scope.IsError)
        {
            return scope.Error;
        }

        // why: first, because this is the owner-only read: a session gets its refusal before anything else is read
        var choices = await engine.IssueChoices(scope.Value, cancellationToken).ConfigureAwait(false);
        if (choices.IsError)
        {
            return choices.Error;
        }

        // why: connected means what it means on the issue list, the issue feed is set up, so the list and its filters never disagree
        var feeds = await engine.Progress(scope.Value, cancellationToken).ConfigureAwait(false);
        if (feeds.IsError)
        {
            return feeds.Error;
        }

        if (!feeds.Value.Any(static f => f.Source == LinearSourceIds.Issues))
        {
            return new LinearWorkspaceLookupsResponse(Connected: false, Viewer: null, Workspace: null, SyncedAt: null, [], [], [], []);
        }

        // why: a Context that can't say who owns the key leaves the viewer unknown, as the issue list does; the choices are still good
        var identity = await engine.Projects(new ProjectFactsRequest([]), scope.Value, cancellationToken).ConfigureAwait(false);
        var viewer = identity.IsSuccess && identity.Value.Owner is { } who ? new LinearPerson(who.Id.Value, who.Name ?? who.Id.Value) : null;
        return Workspace(choices.Value, viewer, clock.GetUtcNow());
    }

    private static LinearWorkspaceLookupsResponse Workspace(LinearFilterChoices stored, LinearPerson? viewer, DateTimeOffset now) => new(
        Connected: true,
        viewer,
        stored.WorkspaceUrlKey is { } key ? new LinearWorkspaceRef(key) : null,
        OldestRead(stored.Parts),
        [.. stored.Teams.Select(t => new LinearWorkspaceTeam(t.TeamId?.Value, t.TeamKey, t.Name, t.SyncedAt, States(t), Members(t), Labels(t), Cycles(t, now)))],
        [.. stored.Projects.Select(static p => new LinearProjectOption(p.Id.Value, p.Name, [.. p.TeamIds.Select(static t => t.Value)], p.LeadId?.Value, p.State))],
        [.. stored.Initiatives.Select(static i => new LinearInitiativeOption(i.Id.Value, i.Name, i.OwnerId?.Value, [.. i.ProjectIds.Select(static p => p.Value)]))],
        [.. stored.Parts.Where(static p => p.Code is not null).Select(static p => new LinearPartFailure(PartName(p.Part), p.Code ?? string.Empty))]);

    // why: a part that failed and was never read is named as failed, so it must not keep the other parts' time from showing; a part that only waits for its first read does keep it null
    private static DateTimeOffset? OldestRead(IReadOnlyList<LinearLookupPartState> parts)
    {
        var counted = parts.Where(static p => p.SyncedAt is not null || p.Code is null).ToList();
        return counted.Exists(static p => p.SyncedAt is null) ? null : counted.Min(static p => p.SyncedAt);
    }

    private static string PartName(LinearLookupPart part) => part switch
    {
        LinearLookupPart.Teams => "teams",
        LinearLookupPart.Projects => "projects",
        LinearLookupPart.Initiatives => "initiatives",
        _ => throw new ArgumentOutOfRangeException(nameof(part), part, "not a part of the Linear lookups"),
    };

    private static List<LinearStateOption> States(LinearTeamLookups team) => [.. team.States.Select(static s => new LinearStateOption(s.Id.Value, s.Name, s.Type, s.Position))];

    // why: inactive members stay, because older issues are still assigned to them
    private static List<LinearMemberOption> Members(LinearTeamLookups team) => [.. team.Members.Select(static m => new LinearMemberOption(m.Id.Value, m.Name, m.Active))];

    private static List<LinearLabelOption> Labels(LinearTeamLookups team) => [.. team.Labels.Select(static l => new LinearLabelOption(l.Id.Value, l.Name, l.Color))];

    private static List<LinearCycleOption> Cycles(LinearTeamLookups team, DateTimeOffset now) =>
        [.. team.Cycles.Select(c => new LinearCycleOption(c.Id.Value, c.Number, c.Name ?? $"Cycle {c.Number.ToString(CultureInfo.InvariantCulture)}", c.StartsAt, c.EndsAt, c.StartsAt <= now && now < c.EndsAt))];
}
