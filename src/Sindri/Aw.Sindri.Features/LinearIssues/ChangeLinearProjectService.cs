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
/// Edits a Linear project (boards spec D5, #4980), in this order: the caller check (SND-AUTH-002 for neither a person nor an agent session); the fields (SND-CLI-003); Linear's live read (SND-LINEAR-005); the lead among the project's teams' members
/// (SND-LINEAR-006); a change Linear already holds is applied with nothing sent; an opened value Linear has changed since is a conflict with nothing sent (an opened lead is a Linear id; a person's opened name or description is Linear's own text as their live read gave it, <see cref="GetLiveLinearProjectService"/>, compared character for character; a session's is the hash of it, the only thing its live read gave, #5489); then Context's change. A session's answers carry no text of Linear's but the cleaned copy in a 409. An edit Linear took is 'applied' even when its ledger event failed: the answer then carries that error's code as its warning.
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
            return new LinearProjectChangeResult(new LinearProjectChangeApplied("applied", AlreadyApplied: true, LinearProjectWriteView.Of(edit.Live).For(callers), Slow: false), Conflict: null);
        }

        // why: an opened value is Linear's own text, or its hash, read live just before (GET /sindri/linear/projects/{project}, #5489), so any difference is somebody's change: a link whose address alone changed too
        var differing = edit.Opened.Where(f => !f.Holds(edit.Live)).ToList();
        return differing.Count > 0
            ? Conflict(edit, differing)
            : await Send(edit, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<LinearProjectChangeResult>> Send(Edit edit, CancellationToken cancellationToken)
    {
        // why: Context reads the project once more to send it, so it gets what was read here: a change made between the two is a conflict too (#5602)
        var change = LinearProjectFields.ToChange(edit.Set) with { Seen = edit.Live };
        var sent = await engine.ChangeProject(edit.Live.Id, change, edit.Owner, cancellationToken).ConfigureAwait(false);
        if (sent.IsError)
        {
            return LinearWriteFailures.Of(sent.Error);
        }

        if (sent.Value is LinearProjectWriteConflict moved)
        {
            return Conflict(edit with { Live = moved.Now }, Moved(edit, moved.Now));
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
        return new LinearProjectChangeResult(new LinearProjectChangeApplied("applied", AlreadyApplied: false, project.For(callers), applied.FoundOnReread, failed?.Code), Conflict: null);
    }

    // the opened values that no longer hold; a field the edit sets but opened no value for stands as this request first read it
    private List<LinearProjectOpenedValue> Moved(Edit edit, LinearProjectView now)
    {
        var session = callers.Current?.Class == CallerClass.Session;
        var unopened = edit.Set
            .Where(s => !edit.Opened.Any(o => string.Equals(o.Field, s.Key, StringComparison.Ordinal)))
            .Select(s => LinearProjectOpenedValue.Seen(edit.Live, s.Key, session));
        return [.. edit.Opened.Concat(unopened).Where(f => !f.Holds(now))];
    }

    private async ValueTask<Result<Edit>> Prepare(ChangeLinearProjectRequest request, CancellationToken cancellationToken)
    {
        var fields = Fields(request, callers.Current?.Class == CallerClass.Session);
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

    private static Result<(ExternalId Project, IReadOnlyList<KeyValuePair<string, string?>> Set, IReadOnlyList<LinearProjectOpenedValue> Opened)> Fields(ChangeLinearProjectRequest request, bool session)
    {
        if (!ExternalId.TryFrom(request.Project, out var project))
        {
            return SindriErrors.InvalidInput.With("the project is its Linear id, or the id at the end of its url");
        }

        var set = LinearProjectFields.Read(request.Set, "set");
        var opened = LinearProjectOpenedValue.Read(request, session);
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

    // why: a session gets no text of Linear's own, so what it is shown of the name and the description is the cleaned copy, as the projects feed would store it
    private Result<LinearProjectChangeResult> Conflict(Edit edit, List<LinearProjectOpenedValue> differing)
    {
        var shown = LinearProjectWriteView.Of(edit.Live);
        if (callers.Current?.Class == CallerClass.Session)
        {
            var cleaned = engine.AsStored(edit.Live, edit.Owner);
            if (cleaned.IsError)
            {
                return cleaned.Error;
            }

            shown = shown.ForSession(LinearProjectWriteView.Of(cleaned.Value));
        }

        return new LinearProjectChangeResult(Applied: null, new LinearProjectChangeConflict(
            [.. differing.Select(f => new LinearFieldConflict(f.Field, LinearChangeFields.Json(f.Value), LinearChangeFields.Json(LinearProjectFields.Live(shown, f.Field))))],
            shown));
    }

    private sealed record Edit(LinearProjectView Live, IReadOnlyList<KeyValuePair<string, string?>> Set, IReadOnlyList<LinearProjectOpenedValue> Opened, ContextScope Owner);
}
