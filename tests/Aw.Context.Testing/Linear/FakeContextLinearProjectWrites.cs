using System.Text.RegularExpressions;
using Aw.Context.Core;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Facade;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Context.Core.Sync;
using Aw.Context.Core.Trust;
using Aw.Context.Testing.Engine;
using Aw.Kernel;

namespace Aw.Context.Testing.Linear;

/// <summary>
/// A scripted <see cref="IContextLinearProjectWrites"/> for the tests of whatever calls it. A test scripts the next write's outcome with <see cref="Next"/> or <see cref="NextError"/>, and gives a project to change or post on with <see cref="SetLive"/>;
/// every call that gets past the session and limit checks is recorded in <see cref="Calls"/>. An unscripted create answers Applied with a project built from the draft, whose id is the client id; a change applies the sent fields to the live project;
/// a status update answers Posted and stored, by <see cref="AuthorId"/> at <see cref="Now"/>. A change or an update of a project nobody set is SND-LINEAR-005. <see cref="AsStored"/> keeps a markdown link's text only, then cleans with <see cref="FakeScrubber"/>.
/// </summary>
public sealed partial class FakeContextLinearProjectWrites : IContextLinearProjectWrites
{
    /// <summary>When every unscripted write happened.</summary>
    public static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly Lock _gate = new();
    private readonly List<FakeLinearProjectWriteCall> _calls = [];
    private readonly Queue<Result<LinearProjectWriteOutcome>> _scripts = new();
    private readonly Dictionary<ExternalId, LinearProjectView> _live = [];

    /// <summary>Who posts the status updates.</summary>
    public static ExternalId AuthorId => ExternalId.From("fake-user-owner");

    /// <summary>Every call that was sent, in order: a call refused for a session, a limit or a project nobody set is not here.</summary>
    public IReadOnlyList<FakeLinearProjectWriteCall> Calls
    {
        get
        {
            lock (_gate)
            {
                return [.. _calls];
            }
        }
    }

    /// <summary>Runs as each edit arrives, before the fake looks at its project: a teammate's change in that window.</summary>
    public Action? BeforeChange { get; set; }

    /// <summary>Scripts the next write to end this way. Scripts are used in order, one per write.</summary>
    /// <param name="outcome">How the write ends.</param>
    public void Next(LinearProjectWriteOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        lock (_gate)
        {
            _scripts.Enqueue(outcome);
        }
    }

    /// <summary>Scripts the next write to be refused with this error.</summary>
    /// <param name="error">The error.</param>
    public void NextError(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        lock (_gate)
        {
            _scripts.Enqueue(error);
        }
    }

    /// <summary>Puts a project in the fake's Linear.</summary>
    /// <param name="project">The project as Linear has it.</param>
    public void SetLive(LinearProjectView project)
    {
        ArgumentNullException.ThrowIfNull(project);
        lock (_gate)
        {
            _live[project.Id] = project;
        }
    }

    /// <summary>Gives a project that a read by <paramref name="asked"/> answers, as Linear does for the id at the end of a url; its own id stays.</summary>
    /// <param name="project">The project.</param>
    /// <param name="asked">The other id it answers to.</param>
    public void SetLive(LinearProjectView project, ExternalId asked)
    {
        SetLive(project);
        lock (_gate)
        {
            _live[asked] = project;
        }
    }

    /// <inheritdoc />
    public ValueTask<Result<LinearProjectView>> LiveProject(ExternalId projectId, ContextScope scope, CancellationToken cancellationToken)
    {
        if (Refuse(scope) is { } refused)
        {
            return ValueTask.FromResult<Result<LinearProjectView>>(refused);
        }

        lock (_gate)
        {
            _calls.Add(new FakeLinearProjectWriteCall("LiveProject", projectId));
            return ValueTask.FromResult(_live.TryGetValue(projectId, out var found) ? found : (Result<LinearProjectView>)Missing(projectId));
        }
    }

    /// <inheritdoc />
    public Result<LinearProjectView> AsStored(LinearProjectView live, ContextScope scope)
    {
        ArgumentNullException.ThrowIfNull(live);
        if (Refuse(scope) is { } refused)
        {
            return refused;
        }

        var name = Clean(live.Name, singleLine: true);
        var description = Clean(live.Description ?? string.Empty, singleLine: false);
        return live with
        {
            Name = UntrustedFence.Cap(name.Text),
            Description = string.IsNullOrWhiteSpace(description.Text) ? null : UntrustedFence.Cap(description.Text, RecordBatches.MaxDescription),
        };
    }

    /// <inheritdoc />
    public ValueTask<Result<LinearProjectWriteOutcome>> CreateProject(LinearProjectDraft draft, LinearClientId clientId, ContextScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(clientId);
        return Write(scope, LinearWriteLimits.ProjectDraft(draft), new FakeLinearProjectWriteCall("CreateProject", ClientId: clientId, Draft: draft), _ =>
        {
            var created = new LinearProjectView(
                ExternalId.From(clientId.Value), draft.Name, draft.Description, "https://linear.fake/project/" + clientId.Value[..8], "backlog", draft.LeadId, draft.StartDate, draft.TargetDate, ["ENG"], Now);
            _live[created.Id] = created;
            return new LinearProjectWriteApplied(created);
        });
    }

    /// <inheritdoc />
    public ValueTask<Result<LinearProjectWriteOutcome>> ChangeProject(ExternalId projectId, LinearProjectChange change, ContextScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        BeforeChange?.Invoke();
        return Write(scope, LinearWriteLimits.ProjectChange(change), new FakeLinearProjectWriteCall("ChangeProject", projectId, Change: change), project =>
        {
            var changed = Apply(project, change);
            _live[changed.Id] = changed;
            return new LinearProjectWriteApplied(changed);
        });
    }

    /// <inheritdoc />
    public ValueTask<Result<LinearProjectWriteOutcome>> PostProjectUpdate(ExternalId projectId, LinearProjectUpdateDraft update, ContextScope scope, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(update);
        return Write(
            scope, LinearWriteLimits.ProjectUpdate(update), new FakeLinearProjectWriteCall("PostProjectUpdate", projectId, update.ClientId, Update: update),
            _ => new LinearProjectUpdatePosted(new LinearProjectUpdateRow(ExternalId.From(update.ClientId.Value), projectId, update.Health, update.Body, AuthorId, Now), Stored: true));
    }

    private static ScrubbedField Clean(string raw, bool singleLine) => new FakeScrubber().Clean(Link.Replace(raw, "${text}"), singleLine);

    [GeneratedRegex(@"\[(?<text>[^\]]*)\]\([^)]*\)", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Link { get; }

    private static Error? Refuse(ContextScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return scope.Caller.Kind == ContextCallerKind.Session ? ContextErrors.SessionsDisabled.With("Linear writes are the owner's, not an agent session's") : null;
    }

    private static Error Missing(ExternalId projectId) => LinearHubErrors.IssueNotFound.With($"No Linear project {projectId.Value} in your teams (deleted, or moved).");

    private static LinearProjectView None { get; } = new(ExternalId.From("none"), "none", Description: null, Url: null, State: null, LeadId: null, StartDate: null, TargetDate: null, [], Now);

    // why: the session, limit and project checks come before the record and the script, so a refused call sends nothing and uses up no script
    private ValueTask<Result<LinearProjectWriteOutcome>> Write(ContextScope scope, Error? limit, FakeLinearProjectWriteCall call, Func<LinearProjectView, LinearProjectWriteOutcome> unscripted)
    {
        if ((Refuse(scope) ?? limit) is { } refused)
        {
            return ValueTask.FromResult<Result<LinearProjectWriteOutcome>>(refused);
        }

        lock (_gate)
        {
            var project = None;
            if (call.ProjectId is { } id && !_live.TryGetValue(id, out project))
            {
                return ValueTask.FromResult<Result<LinearProjectWriteOutcome>>(Missing(id));
            }

            if (call.Change?.Overwrites(project) == true)
            {
                return ValueTask.FromResult<Result<LinearProjectWriteOutcome>>(new LinearProjectWriteConflict(project));
            }

            _calls.Add(call);
            return ValueTask.FromResult(_scripts.Count > 0 ? _scripts.Dequeue() : unscripted(project));
        }
    }

    private static LinearProjectView Apply(LinearProjectView project, LinearProjectChange change) => project with
    {
        Name = change.Name is { IsSet: true, Value: { } name } ? name : project.Name,
        Description = change.Description.IsSet ? change.Description.Value : project.Description,
        LeadId = change.LeadId.IsSet ? change.LeadId.Value : project.LeadId,
        StartDate = change.StartDate.IsSet ? change.StartDate.Value : project.StartDate,
        TargetDate = change.TargetDate.IsSet ? change.TargetDate.Value : project.TargetDate,
    };
}
