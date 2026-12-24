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
/// Edits a Linear project as the owner (boards spec D5, #4980), in this order: the caller check (SND-AUTH-002 for neither a person nor an agent session); the fields (SND-CLI-003); Linear's live read (SND-LINEAR-005); the lead among the project's teams' members
/// (SND-LINEAR-006); a change Linear already holds is applied with nothing sent; an opened value Linear has changed since is a conflict with nothing sent (an opened lead is a Linear id; an opened name or description is also compared with Linear's cleaned the way Sindri stores it, <see cref="IContextLinearProjectWrites.AsStored"/>, so the clean alone is no conflict); then Context's change. An edit Linear took is 'applied' even when its ledger event failed: the answer then carries that error's code as its warning.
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
        if (OwnerCaller.RefusalUnlessPaired(callers, "Editing a Linear project") is { } refused)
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

        var differing = Differing(edit);
        if (differing.IsError)
        {
            return differing.Error;
        }

        return differing.Value.Count > 0
            ? new LinearProjectChangeResult(Applied: null, Conflict(edit.Live, differing.Value))
            : await Send(edit, cancellationToken).ConfigureAwait(false);
    }

    // why: Sindri stores a name and a description after the ingest clean (a link keeps only its text), so the value a form opened with is that text, and Linear's raw one differs with nobody having changed it
    private Result<List<KeyValuePair<string, string?>>> Differing(Edit edit)
    {
        var differing = edit.Opened.Where(f => !Holds(edit.Live, f)).ToList();
        if (!differing.Exists(static f => IsText(f.Key)))
        {
            return differing;
        }

        var stored = engine.AsStored(edit.Live, edit.Owner);
        return stored.IsError ? LinearWriteFailures.Of(stored.Error) : differing.Where(f => !IsText(f.Key) || !Holds(stored.Value, f)).ToList();
    }

    private static bool IsText(string field) => string.Equals(field, LinearProjectFields.Name, StringComparison.Ordinal) || string.Equals(field, LinearProjectFields.Description, StringComparison.Ordinal);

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
        // why: Linear has the write, so an error here would have the caller send it again; and a caller that hangs up must not cancel the record of it
        var failed = await recorder.RecordProject(new LinearProjectWrite(EventTypes.LinearProjectChanged, project.Project, ClientId: null, fields), CancellationToken.None).ConfigureAwait(false);
        return new LinearProjectChangeResult(new LinearProjectChangeApplied("applied", AlreadyApplied: false, project, applied.FoundOnReread, failed?.Code), Conflict: null);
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

        var lookups = LeadOf(set) is null ? ([], null) : await Lookups(live.Value, cancellationToken).ConfigureAwait(false);
        var resolved = Resolved(set, lookups);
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

    private static string? LeadOf(IReadOnlyList<KeyValuePair<string, string?>> fields) => fields.FirstOrDefault(static f => f.Key == LinearProjectFields.Lead).Value;

    private static IReadOnlyList<KeyValuePair<string, string?>> WithLead(IReadOnlyList<KeyValuePair<string, string?>> fields, Func<string, string?> lead) =>
        [.. fields.Select(f => f.Key == LinearProjectFields.Lead && f.Value is { } text ? new KeyValuePair<string, string?>(f.Key, lead(text)) : f)];

    // the lookups of the project's teams that could be read, and the first error of those that couldn't
    private async ValueTask<(List<LinearLookupsResponse> Teams, Error? Missing)> Lookups(LinearProjectView live, CancellationToken cancellationToken)
    {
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

        return (lookups, missing);
    }

    // why: the owner may type the lead's name, and Linear takes only an id: the name is looked up among the members of the project's own teams
    private static Result<IReadOnlyList<KeyValuePair<string, string?>>> Resolved(IReadOnlyList<KeyValuePair<string, string?>> set, (List<LinearLookupsResponse> Teams, Error? Missing) lookups)
    {
        if (LeadOf(set) is not { } lead)
        {
            return Results.Success(set);
        }

        if (lookups.Teams.Count == 0)
        {
            return lookups.Missing ?? SindriErrors.LinearBadValue.With("the project has no team, so Sindri can't look the lead up (fix: set the lead in Linear)");
        }

        var found = LinearProjectLeads.Find(lead, lookups.Teams);
        return found.IsError ? found.Error : Results.Success(WithLead(set, _ => found.Value.Value));
    }

    private static bool Holds(LinearProjectView live, KeyValuePair<string, string?> field) => string.Equals(LinearProjectFields.Live(live, field.Key), field.Value, StringComparison.Ordinal);

    private static LinearProjectChangeConflict Conflict(LinearProjectView live, List<KeyValuePair<string, string?>> differing) => new(
        [.. differing.Select(f => new LinearFieldConflict(f.Key, LinearChangeFields.Json(f.Value), LinearChangeFields.Json(LinearProjectFields.Live(live, f.Key))))],
        LinearProjectWriteView.Of(live));

    private sealed record Edit(LinearProjectView Live, IReadOnlyList<KeyValuePair<string, string?>> Set, IReadOnlyList<KeyValuePair<string, string?>> Opened, ContextScope Owner);
}
