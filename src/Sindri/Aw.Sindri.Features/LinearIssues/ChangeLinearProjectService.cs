using Aw.Context.Core.Engine;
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
/// Edits a Linear project as the owner (boards spec D5, #4980), in this order: the owner check (SND-AUTH-002 for a session); the fields (SND-CLI-003); Linear's live read (SND-LINEAR-005); the lead among the project's teams' members
/// (SND-LINEAR-006); a change Linear already holds is applied with nothing sent; an opened value Linear has changed since is a conflict with nothing sent; then Context's change.
/// </summary>
/// <param name="callers">The current caller.</param>
/// <param name="scopes">The owner's scope.</param>
/// <param name="teams">The lookups of the project's teams.</param>
/// <param name="engine">Context's Linear project writes.</param>
/// <param name="recorder">Records the write.</param>
internal sealed class ChangeLinearProjectService(ICallerContextAccessor callers, LinearScopes scopes, LinearTeamGate teams, IContextLinearProjectWrites engine, ILinearWriteRecorder recorder)
    : IService<ChangeLinearProjectRequest, LinearProjectChangeResult>
{
    public async ValueTask<Result<LinearProjectChangeResult>> Handle(ChangeLinearProjectRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.Refusal(callers, "Editing a Linear project") is { } refused)
        {
            return refused;
        }

        var prepared = await Prepare(request, cancellationToken).ConfigureAwait(false);
        if (prepared.IsError)
        {
            return prepared.Error;
        }

        var edit = prepared.Value;
        if (edit.Set.All(f => Holds(edit.Live, f)))
        {
            return new LinearProjectChangeResult(new LinearProjectChangeApplied("applied", AlreadyApplied: true, LinearProjectWriteView.Of(edit.Live), Slow: false), Conflict: null);
        }

        var differing = edit.Opened.Where(f => !Holds(edit.Live, f)).ToList();
        return differing.Count > 0
            ? new LinearProjectChangeResult(Applied: null, Conflict(edit.Live, differing))
            : await Send(edit, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<LinearProjectChangeResult>> Send(Edit edit, CancellationToken cancellationToken)
    {
        var sent = await engine.ChangeProject(edit.Live.Id, LinearProjectFields.ToChange(edit.Set), edit.Owner, cancellationToken).ConfigureAwait(false);
        if (sent.IsError)
        {
            return LinearWriteFailures.Of(sent.Error);
        }

        if (sent.Value is not LinearProjectWriteApplied applied)
        {
            return SindriErrors.LinearNoAnswer.With("Linear didn't confirm the change to the project, and the re-read couldn't tell (fix: retry; the same edit is safe to send twice)")
                .WithExtension("outcome", LinearChangeFields.Text("unknown"));
        }

        var project = LinearProjectWriteView.Of(applied.Project);
        var fields = string.Join(',', edit.Set.Select(static f => f.Key));
        return await recorder.RecordProject(new LinearProjectWrite(EventTypes.LinearProjectChanged, project.Project, ClientId: null, fields), cancellationToken).ConfigureAwait(false) is { } failed
            ? failed
            : new LinearProjectChangeResult(new LinearProjectChangeApplied("applied", AlreadyApplied: false, project, applied.FoundOnReread), Conflict: null);
    }

    private async ValueTask<Result<Edit>> Prepare(ChangeLinearProjectRequest request, CancellationToken cancellationToken)
    {
        var fields = Fields(request);
        if (fields.IsError)
        {
            return fields.Error;
        }

        var scope = await scopes.Write(cancellationToken).ConfigureAwait(false);
        if (scope.IsError)
        {
            return scope.Error;
        }

        var (project, set, opened) = fields.Value;
        var live = await engine.LiveProject(project, scope.Value, cancellationToken).ConfigureAwait(false);
        if (live.IsError)
        {
            return LinearWriteFailures.Of(live.Error);
        }

        var resolved = await Resolved(set, live.Value, cancellationToken).ConfigureAwait(false);
        return resolved.IsError ? resolved.Error : new Edit(live.Value, resolved.Value, opened, scope.Value);
    }

    private static Result<(ExternalId Project, IReadOnlyList<KeyValuePair<string, string?>> Set, IReadOnlyList<KeyValuePair<string, string?>> Opened)> Fields(ChangeLinearProjectRequest request)
    {
        if (!ExternalId.TryFrom(request.Project, out var project))
        {
            return SindriErrors.InvalidInput.With("the project is its Linear id, or the id at the end of its url");
        }

        var set = LinearProjectFields.Read(request.Set, "set");
        var opened = LinearProjectFields.Read(request.Opened, "opened");
        return set.IsError ? set.Error
            : opened.IsError ? opened.Error
            : set.Value.Count == 0 ? SindriErrors.InvalidInput.With("set names no field to change (fix: send the fields the edit changed)")
            : (project, set.Value, opened.Value);
    }

    // why: the owner may type the lead's name, and Linear takes only an id: the name is looked up among the members of the project's own teams
    private async ValueTask<Result<IReadOnlyList<KeyValuePair<string, string?>>>> Resolved(IReadOnlyList<KeyValuePair<string, string?>> set, LinearProjectView live, CancellationToken cancellationToken)
    {
        if (set.FirstOrDefault(static f => f.Key == LinearProjectFields.Lead).Value is not { } lead)
        {
            return Results.Success(set);
        }

        var lookups = new List<LinearLookupsResponse>();
        Error? missing = null;
        foreach (var key in live.TeamKeys)
        {
            var team = await teams.Picked(key, cancellationToken).ConfigureAwait(false);
            if (team.IsError)
            {
                missing ??= team.Error;
                continue;
            }

            lookups.Add(team.Value);
        }

        if (lookups.Count == 0)
        {
            return missing ?? SindriErrors.LinearBadValue.With("the project has no team, so Sindri can't look the lead up (fix: set the lead in Linear)");
        }

        var found = LinearProjectLeads.Find(lead, lookups);
        return found.IsError
            ? found.Error
            : Results.Success<IReadOnlyList<KeyValuePair<string, string?>>>([.. set.Select(f => f.Key == LinearProjectFields.Lead ? new KeyValuePair<string, string?>(f.Key, found.Value.Value) : f)]);
    }

    private static bool Holds(LinearProjectView live, KeyValuePair<string, string?> field) => string.Equals(LinearProjectFields.Live(live, field.Key), field.Value, StringComparison.Ordinal);

    private static LinearProjectChangeConflict Conflict(LinearProjectView live, List<KeyValuePair<string, string?>> differing) => new(
        [.. differing.Select(f => new LinearFieldConflict(f.Key, LinearChangeFields.Json(f.Value), LinearChangeFields.Json(LinearProjectFields.Live(live, f.Key))))],
        LinearProjectWriteView.Of(live));

    private sealed record Edit(LinearProjectView Live, IReadOnlyList<KeyValuePair<string, string?>> Set, IReadOnlyList<KeyValuePair<string, string?>> Opened, ContextScope Owner);
}
