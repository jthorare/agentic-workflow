using Aw.Context.Core.Linear;
using Aw.Context.Core.Sources;
using Aw.Kernel;

namespace Aw.Context.Testing.Records;

/// <summary>The in-memory <see cref="ILinearLookupStore"/>: the last <see cref="LinearTeamLookups"/> of each team behind a lock. It passes <see cref="LinearLookupStoreContract{TStore}"/>.</summary>
public sealed class FakeLinearLookupStore : ILinearLookupStore
{
    private readonly Lock _gate = new();
    private readonly Dictionary<ExternalId, LinearTeamLookups> _teams = [];
    private readonly Dictionary<LinearLookupPart, LinearLookupPartState> _parts = [];
    private IReadOnlyList<LinearLookupProject> _projects = [];
    private IReadOnlyList<LinearLookupInitiative> _initiatives = [];
    private int _replaces;
    private string? _urlKey;

    /// <summary>How many times a team was replaced.</summary>
    public int Replaces => Volatile.Read(ref _replaces);

    /// <summary>What the store holds for a team.</summary>
    /// <param name="teamId">The team's Linear id.</param>
    /// <returns>The team's lists, or null when none was ever stored.</returns>
    public LinearTeamLookups? Team(ExternalId teamId)
    {
        lock (_gate)
        {
            return _teams.GetValueOrDefault(teamId);
        }
    }

    /// <inheritdoc />
    public ValueTask<Result<LinearTeamLookups?>> Team(string teamKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(teamKey);
        lock (_gate)
        {
            var team = _teams.Values.FirstOrDefault(t => string.Equals(t.TeamKey, teamKey, StringComparison.Ordinal));
            return ValueTask.FromResult(Results.Success(team is null ? null : Sorted(team)));
        }
    }

    /// <inheritdoc />
    public ValueTask<Result<Unit>> ReplaceWorkspaceUrlKey(string urlKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(urlKey);
        lock (_gate)
        {
            if (_urlKey is { } stored && !string.Equals(stored, urlKey, StringComparison.Ordinal))
            {
                _teams.Clear();
                _parts.Clear();
                _projects = [];
                _initiatives = [];
            }

            _urlKey = urlKey;
        }

        return ValueTask.FromResult<Result<Unit>>(Unit.Value);
    }

    /// <inheritdoc />
    public ValueTask<Result<string?>> WorkspaceUrlKey(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return ValueTask.FromResult(Results.Success(_urlKey));
        }
    }

    /// <inheritdoc />
    public ValueTask<Result<Unit>> ReplaceTeam(LinearTeamLookups team, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(team);
        lock (_gate)
        {
            _teams[team.TeamId ?? throw new ArgumentException("A team is stored under its Linear id.", nameof(team))] = team;
        }

        _ = Interlocked.Increment(ref _replaces);
        return ValueTask.FromResult<Result<Unit>>(Unit.Value);
    }

    /// <inheritdoc />
    public ValueTask<Result<Unit>> KeepTeams(IReadOnlyList<ExternalId> teams, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(teams);
        lock (_gate)
        {
            foreach (var gone in _teams.Keys.Except(teams).ToList())
            {
                _ = _teams.Remove(gone);
            }

            return Read(LinearLookupPart.Teams, at);
        }
    }

    /// <inheritdoc />
    public ValueTask<Result<Unit>> ReplaceProjects(IReadOnlyList<LinearLookupProject> projects, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(projects);
        lock (_gate)
        {
            _projects = [.. projects];
            return Read(LinearLookupPart.Projects, at);
        }
    }

    /// <inheritdoc />
    public ValueTask<Result<Unit>> ReplaceInitiatives(IReadOnlyList<LinearLookupInitiative> initiatives, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(initiatives);
        lock (_gate)
        {
            _initiatives = [.. initiatives];
            return Read(LinearLookupPart.Initiatives, at);
        }
    }

    /// <inheritdoc />
    public ValueTask<Result<Unit>> KeepFailure(LinearLookupPart part, string code, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(code);
        lock (_gate)
        {
            _parts[part] = new LinearLookupPartState(part, _parts.GetValueOrDefault(part)?.SyncedAt, code);
        }

        return ValueTask.FromResult<Result<Unit>>(Unit.Value);
    }

    /// <inheritdoc />
    public ValueTask<Result<LinearFilterChoices>> Choices(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return ValueTask.FromResult<Result<LinearFilterChoices>>(new LinearFilterChoices(
                _urlKey,
                [.. _teams.Values.OrderBy(static t => t.TeamKey, StringComparer.Ordinal).Select(Sorted)],
                [.. _projects.OrderBy(static p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(static p => p.Name, StringComparer.Ordinal).ThenBy(static p => p.Id.Value, StringComparer.Ordinal)
                    .Select(static p => p with { TeamIds = [.. p.TeamIds.Distinct().OrderBy(static t => t.Value, StringComparer.Ordinal)] })],
                [.. _initiatives.OrderBy(static i => i.Name, StringComparer.OrdinalIgnoreCase).ThenBy(static i => i.Name, StringComparer.Ordinal).ThenBy(static i => i.Id.Value, StringComparer.Ordinal)
                    .Select(static i => i with { ProjectIds = [.. i.ProjectIds.Distinct().OrderBy(static p => p.Value, StringComparer.Ordinal)] })],
                [.. LinearFilterChoices.Empty.Parts.Select(p => _parts.GetValueOrDefault(p.Part) ?? p)]));
        }
    }

    // called with the lock held: the part was read whole, so a kept failure is over
    private ValueTask<Result<Unit>> Read(LinearLookupPart part, DateTimeOffset at)
    {
        _parts[part] = new LinearLookupPartState(part, at, Code: null);
        return ValueTask.FromResult<Result<Unit>>(Unit.Value);
    }

    // the order a real store reads a team in: states by position, cycles by start, members and labels by name
    private static LinearTeamLookups Sorted(LinearTeamLookups team) => team with
    {
        States = [.. team.States.OrderBy(static s => s.Position).ThenBy(static s => s.Name, StringComparer.Ordinal).ThenBy(static s => s.Id.Value, StringComparer.Ordinal)],
        Cycles = [.. team.Cycles.OrderBy(static c => c.StartsAt).ThenBy(static c => c.Number).ThenBy(static c => c.Id.Value, StringComparer.Ordinal)],
        Members = [.. team.Members.OrderBy(static m => m.Name, StringComparer.OrdinalIgnoreCase).ThenBy(static m => m.Name, StringComparer.Ordinal).ThenBy(static m => m.Id.Value, StringComparer.Ordinal)],
        Labels = [.. team.Labels.OrderBy(static l => l.Name, StringComparer.OrdinalIgnoreCase).ThenBy(static l => l.Name, StringComparer.Ordinal).ThenBy(static l => l.Id.Value, StringComparer.Ordinal)],
    };
}
