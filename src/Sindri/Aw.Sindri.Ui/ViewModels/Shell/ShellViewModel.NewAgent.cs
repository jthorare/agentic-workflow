using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The New agent form in the shell (<see cref="ShellViewModel"/>, continued; agents spec §15.4, U8): N on the Agents page opens it, a 2xx selects the new row and asks for its pane.</summary>
internal sealed partial class ShellViewModel
{
    /// <summary>The form; one for the whole run, so what was typed survives Esc.</summary>
    public NewAgentFormViewModel NewAgent => field ??= Wired(new NewAgentFormViewModel(Health.ApiUrl, _api, Health.Catalog.Clipboard, [], new NewAgentDefaults(Repo: null, Agent: null), () => Guid.NewGuid().ToString("N")[..16]));

    /// <summary>Raised when a start succeeded and its pane should open (the terminal view is the Agents page's).</summary>
    internal event EventHandler<AgentOpenRequestedEventArgs>? AgentPaneRequested;

    // The Agents page's N, and a 2xx: the new row is selected (now or when the list draws it) and its pane is asked for.
    private void WireNewAgent()
    {
        Agents.NewAgentRequested += (_, _) => _ = OpenNewAgent(CancellationToken.None);
        _ = NewAgent;
    }

    private NewAgentFormViewModel Wired(NewAgentFormViewModel form)
    {
        form.OpenRequested += (_, e) =>
        {
            Agents.SelectStarted(e.Started.Id);
            AgentPaneRequested?.Invoke(this, e);
        };
        form.SessionRequested += (_, e) => Navigate(e.Link);
        return form;
    }

    /// <summary>Reads the repos and last choices, then shows the form.</summary>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>A task that completes once the form is shown.</returns>
    internal async Task OpenNewAgent(CancellationToken cancellationToken)
    {
        NewAgent.Open();   // at once: a slow API must not hold the form back, its fields fill when the reads land
        if (Health.ApiUrl() is { } url)
        {
            var setupRead = _api.Setup(url, cancellationToken);
            var lastRead = _api.LastStart(url, cancellationToken);
            var setup = await setupRead.ConfigureAwait(true);
            var last = await lastRead.ConfigureAwait(true);
            if (!setup.IsSuccess)
            {
                return;   // a failed read keeps the repos that loaded before: Start stays on
            }

            var repos = setup.Value.Steps.Where(s => string.Equals(s.Id, "repo", StringComparison.Ordinal)).SelectMany(s => s.Items ?? []).Select(i => new RepoChoice(i.Repo, string.Equals(i.State, "done", StringComparison.Ordinal))).ToList();
            NewAgent.SetRepos(repos, last.IsSuccess ? new NewAgentDefaults(last.Value.Repo, last.Value.Agent) : new NewAgentDefaults(Repo: null, Agent: null));
            await ReadSimilar(url, cancellationToken).ConfigureAwait(true);
        }
    }

    // What the warning is made of: the live sessions and every board's cards. A read that fails only costs that part of the warning.
    private async Task ReadSimilar(Uri url, CancellationToken cancellationToken)
    {
        var sessions = await _api.Sessions(url, new SessionQuery(), cancellationToken).ConfigureAwait(true);
        if (!sessions.IsSuccess || sessions.Value.Sessions.Count == 0)
        {
            NewAgent.Similar.Take([], []);
            return;
        }

        var list = await _api.ListBoards(url, cancellationToken).ConfigureAwait(true);
        var reads = list.IsSuccess ? (list.Value.Boards ?? []).Select(b => _api.GetBoard(url, b.Id, cancellationToken)).ToList() : [];
        var boards = await Task.WhenAll(reads).ConfigureAwait(true);
        NewAgent.Similar.Take([.. boards.Where(b => b.IsSuccess).Select(b => b.Value.Board).OfType<ComposedBoardView>()], sessions.Value.Sessions);
    }
}
