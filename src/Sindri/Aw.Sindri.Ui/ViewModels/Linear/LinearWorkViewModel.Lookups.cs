using Aw.Kernel;
using Aw.Sindri.Ui.Api.Linear;

namespace Aw.Sindri.Ui.ViewModels.Linear;

/// <summary>The filter bar's choices (<see cref="LinearWorkViewModel"/>, continued): what the rows carry, and the connected teams, and the lookups of each team. Choices only grow, so a pick never vanishes.</summary>
internal sealed partial class LinearWorkViewModel
{
    private readonly Dictionary<string, Error> _failedTeams = new(StringComparer.Ordinal);   // teams whose last lookups read failed
    private HashSet<string>? _connected;   // the teams of the last connection read that answered; null before one
    private bool _choicesLineShown;
    private Error? ConnectionFailure { get; set; }   // why the last read of the connection's teams failed; null once one answers

    /// <summary>True while the filter bar's choices could not all be read: the page says why, with Retry, instead of offering fewer in silence.</summary>
    public bool ShowsChoicesFailed => ChoicesFailure is not null && !ShowsConnect && !ShowsReadProblem && !IsSindriOlder;   // one failed line at a time: the list read's line and its Retry come first

    /// <summary>"Couldn't load all filter choices." and why.</summary>
    public string ChoicesFailedText => ChoicesFailure is { } failure ? Labels.LinearChoicesFailed(failure) : string.Empty;

    private Error? ChoicesFailure => ConnectionFailure ?? _failedTeams.Values.FirstOrDefault();

    /// <summary>The choices line and its Retry are about to go: the view asks what holds focus while the button still shows.</summary>
    internal event EventHandler? ChoicesLineLeaving;

    /// <summary>Retry: reads the connected teams and the lookups that are still missing.</summary>
    /// <returns>A task that completes when they are read.</returns>
    internal Task RetryChoices() => _url is { } url ? Reading = Observed(Lookups(url, _shown?.Token ?? CancellationToken.None)) : Task.CompletedTask;

    // The choices the rows themselves offer: lookups have no projects.
    private void OfferFrom(LinearIssueRow row)
    {
        Filter("team").Offer(row.Team.Key, row.Team.Key);
        Filter("state").Offer(row.State.Id, row.State.Name);
        if (row.Project is { } project)
        {
            Filter("project").Offer(project.Id, project.Name);
        }

        if (row.Cycle is { } cycle)
        {
            Filter("cycle").Offer(cycle.Id, cycle.Name);
        }

        if (row.Assignee is { } assignee)
        {
            Filter("assignee").Offer(assignee.Id, assignee.Name);
        }

        foreach (var label in row.Labels)
        {
            Filter("label").Offer(label.Id, label.Name);
        }
    }

    // The connection's teams (#5257): a first open with no issue, or a filtered list, still offers them, and their lookups follow.
    private async Task ConnectedTeams(Uri url, CancellationToken cancellationToken)
    {
        var connection = await _api.LinearConnection(url, cancellationToken).ConfigureAwait(true);
        ConnectionFailure = connection.IsSuccess ? null : connection.Error;
        if (connection.IsSuccess)
        {
            Connected([.. connection.Value.Teams.Select(static t => t.Key)]);
        }

        ChoicesFailureChanged();
    }

    // A team the profile no longer picks is refused from then on (SND-LINEAR-003): its failed read is not a choice that is missing.
    private void Connected(IReadOnlyList<string> teams)
    {
        var connected = new HashSet<string>(teams, StringComparer.OrdinalIgnoreCase);
        _connected = connected;
        foreach (var gone in _failedTeams.Keys.Where(t => !connected.Contains(t)).ToList())
        {
            _ = _failedTeams.Remove(gone);
        }

        foreach (var team in teams)
        {
            Filter("team").Offer(team, team);
        }
    }

    // The lookups of each connected team and each team in the rows, once per team: states, active members, labels and cycles. They are not per-read data, so an answer
    // is used even when a newer list read has started; a team whose lookups failed, or
    // that has not synced yet, is asked again by the next read.
    private async Task Lookups(Uri url, CancellationToken cancellationToken)
    {
        await ConnectedTeams(url, cancellationToken).ConfigureAwait(true);
        var teams = Filter("team").Choices.Select(c => c.Value).OfType<string>().Where(t => !_lookedUp.Contains(t)).ToList();
        foreach (var team in teams)
        {
            // why: marked one at a time, so a read that is cancelled here leaves no later team marked as on its way
            if (_lookedUp.Contains(team) || !_asking.Add(team))
            {
                continue;
            }

            try
            {
                var answer = await _api.LinearLookups(url, team, cancellationToken).ConfigureAwait(true);
                if (answer.IsError)
                {
                    if (_connected is null || _connected.Contains(team))
                    {
                        _failedTeams[team] = answer.Error;
                    }
                }
                else
                {
                    _ = _failedTeams.Remove(team);
                    if (answer.Value.SyncedAt is not null)   // before the first sync the lists are empty: not an answer to keep
                    {
                        _ = _lookedUp.Add(team);
                    }

                    OfferLookups(answer.Value);
                }

                ChoicesFailureChanged();
            }
            finally
            {
                _ = _asking.Remove(team);
            }
        }
    }

    private void ChoicesFailureChanged()
    {
        if (_choicesLineShown && !ShowsChoicesFailed)
        {
            ChoicesLineLeaving?.Invoke(this, EventArgs.Empty);
        }

        _choicesLineShown = ShowsChoicesFailed;
        OnChanged(nameof(ShowsChoicesFailed));
        OnChanged(nameof(ChoicesFailedText));
    }

    private void OfferLookups(LinearLookups lookups)
    {
        foreach (var state in lookups.States)
        {
            Filter("state").Offer(state.Id, state.Name, state.Position);
        }

        foreach (var member in lookups.Members.Where(m => m.Active))
        {
            Filter("assignee").Offer(member.Id, member.Name);
        }

        foreach (var label in lookups.Labels)
        {
            Filter("label").Offer(label.Id, label.Name);
        }

        foreach (var cycle in lookups.Cycles)
        {
            Filter("cycle").Offer(cycle.Id, cycle.Name);
        }
    }
}
