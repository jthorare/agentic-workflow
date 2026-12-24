using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Linear;

namespace Aw.Sindri.Features.LinearIssues;

/// <summary>
/// Creates a Linear project (boards spec D5, #4980), in this order: the caller check (SND-AUTH-002 for neither a person nor an agent session; a session's answer has no project text, #5489); the client id and the team list (SND-CLI-003); each team must be a picked one (SND-LINEAR-003) and the lead one of
/// their members (SND-LINEAR-006); then Context creates it with the client id, so a retry never creates twice. A project Linear made is 'applied' even when its ledger event failed: the answer then carries that error's code as its warning. A write Linear never confirmed is SND-LINEAR-011 with the client id to retry with.
/// </summary>
/// <param name="callers">The current caller.</param>
/// <param name="scopes">The owner's scope.</param>
/// <param name="teams">The picked-team check and each team's lookups.</param>
/// <param name="engine">Context's Linear project writes.</param>
/// <param name="recorder">Records the write.</param>
internal sealed class CreateLinearProjectService(ICallerContextAccessor callers, LinearScopes scopes, LinearTeamGate teams, IContextLinearProjectWrites engine, ILinearWriteRecorder recorder)
    : IService<CreateLinearProjectRequest, CreateLinearProjectResponse>
{
    public async ValueTask<Result<CreateLinearProjectResponse>> Handle(CreateLinearProjectRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessPaired(callers, "Creating a Linear project") is { } refused)
        {
            return refused;
        }

        var client = LinearClientId.Parse(request.ClientId);
        if (client.IsError)
        {
            return SindriErrors.InvalidInput.With(client.Error.Message);
        }

        var draft = await Draft(request, cancellationToken).ConfigureAwait(false);
        if (draft.IsError)
        {
            return draft.Error;
        }

        var scope = await scopes.Write(cancellationToken).ConfigureAwait(false);
        if (scope.IsError)
        {
            return scope.Error;
        }

        var sent = await engine.CreateProject(draft.Value, client.Value, scope.Value, cancellationToken).ConfigureAwait(false);
        return sent.IsError ? LinearWriteFailures.Of(sent.Error) : await Outcome(sent.Value, client.Value).ConfigureAwait(false);
    }

    private async ValueTask<Result<CreateLinearProjectResponse>> Outcome(LinearProjectWriteOutcome outcome, LinearClientId client)
    {
        if (outcome is not LinearProjectWriteApplied applied)
        {
            return LinearWriteFailures.NoAnswer($"Linear didn't confirm the new project (fix: retry with the client id {client.Value}; the same one never creates it twice)", client.Value);
        }

        var project = LinearProjectWriteView.Of(applied.Project);
        // why: Linear has the write, so an error here would have the caller send it again; and a caller that hangs up must not cancel the record of it
        var failed = await recorder.RecordProject(new LinearProjectWrite(EventTypes.LinearProjectCreated, project.Project, client.Value, Fields: null), CancellationToken.None).ConfigureAwait(false);
        return new CreateLinearProjectResponse("applied", client.Value, project.For(callers), applied.FoundOnReread, failed?.Code);
    }

    private async ValueTask<Result<LinearProjectDraft>> Draft(CreateLinearProjectRequest request, CancellationToken cancellationToken)
    {
        var picked = await Picked(request.Teams ?? [], cancellationToken).ConfigureAwait(false);
        if (picked.IsError)
        {
            return picked.Error;
        }

        ExternalId? lead = null;
        if (!string.IsNullOrWhiteSpace(request.Lead))
        {
            var found = LinearProjectLeads.Find(request.Lead, [.. picked.Value.Select(static t => t.Lookups)]);
            if (found.IsError)
            {
                return found.Error;
            }

            lead = found.Value;
        }

        var description = string.IsNullOrEmpty(request.Description) ? null : request.Description;
        return new LinearProjectDraft(request.Name, [.. picked.Value.Select(static t => t.Team)], description, lead, request.StartDate, request.TargetDate);
    }

    private async ValueTask<Result<List<(ExternalId Team, LinearLookupsResponse Lookups)>>> Picked(IReadOnlyList<string> asked, CancellationToken cancellationToken)
    {
        var keys = asked.Where(static k => !string.IsNullOrWhiteSpace(k)).Select(static k => k.Trim().ToUpperInvariant()).Distinct(StringComparer.Ordinal).ToList();
        if (keys.Count == 0)
        {
            return SindriErrors.InvalidInput.With("teams needs at least one team key, 'ENG'");
        }

        var picked = new List<(ExternalId Team, LinearLookupsResponse Lookups)>();
        foreach (var key in keys)
        {
            var team = await teams.Picked(key, cancellationToken).ConfigureAwait(false);
            if (team.IsError)
            {
                return team.Error;
            }

            if (team.Value.Team.Uuid is not { } uuid || !ExternalId.TryFrom(uuid, out var id))
            {
                return SindriErrors.LinearBadValue.With($"{key} hasn't synced yet, so Sindri has no id for it (fix: wait for the next sync)");
            }

            picked.Add((id, team.Value));
        }

        return picked;
    }
}
