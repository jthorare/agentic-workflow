using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Api.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The board's GitHub control (<see cref="BoardHubViewModel"/>, continued): connect GitHub, or read the board's repo once GitHub is connected, and the line beside it.</summary>
internal sealed partial class BoardHubViewModel
{
    private string? _offered;   // the repo the control offers to read
    private BoardSourceView? _github;   // the source as last served
    private (string Repo, DateTimeOffset? Synced)? _readingPulls;   // the repo added here, and the last sync at the click
    private (string Repo, string Text)? _readPullsFailed;
    private bool _addingRepo;

    /// <summary>The call to action's words: "Connect GitHub for PR Radar", or "Read pull requests of acme/app" once GitHub is connected.</summary>
    public string ConnectText { get; private set => Set(ref field, value); } = Labels.BoardConnectGithub;

    /// <summary>Asks for the Connections page.</summary>
    internal void RequestConnect() => ConnectRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>The call to action was pressed: adds the offered repo to the ones Sindri reads, or asks for the Connections page when there is none to offer.</summary>
    /// <param name="cancellationToken">Cancels the calls.</param>
    /// <returns>A task that ends when the board shows the answer.</returns>
    internal async Task PressConnect(CancellationToken cancellationToken)
    {
        if (_offered is not { } repo || _url is not { } url)
        {
            RequestConnect();
            return;
        }

        if (_addingRepo)
        {
            return;
        }

        _addingRepo = true;
        try
        {
            var synced = _github?.LastSync;
            var added = await _api.ReadPulls(url, new ReadPullsSend(repo), cancellationToken).ConfigureAwait(true);
            if (added.IsError)
            {
                _readPullsFailed = (repo, Labels.ReadPullsFailed(repo, added.Error));
            }
            else
            {
                (_readingPulls, _readPullsFailed) = ((repo, synced), null);
            }

            await Refresh(url, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            _addingRepo = false;
        }
    }

    // The control stands where the pill is, the only control that turns the filter off, so the filter goes off with it.
    private void ShowSource(ComposedBoardView composed)
    {
        _github = composed.Github;
        var reading = IsReadingPulls(composed);
        _offered = reading ? null : composed.ReadPulls;
        ShowsConnect = _offered is not null || (!reading && _github is not { Usable: true });
        ConnectText = _offered is { } repo ? Labels.ReadPulls(BoardText.Clean(repo)) : Labels.BoardConnectGithub;
        SourceText = SourceLine(reading ? composed.Board.Repo : null);
        if (ShowsConnect)
        {
            SetRadar(on: false);
        }

        MarkClosedPulls(composed.PullsRead && !reading ? composed.Board.Repo : null);
    }

    // why: a repo added a moment ago has no pull requests yet, so while it is first read none of its linked ones reads as closed
    private void MarkClosedPulls(string? readRepo)
    {
        foreach (var card in _cards.Values)
        {
            card.ReadRepo(readRepo);
        }
    }

    private string SourceLine(string? reading)
    {
        if (reading is not null)
        {
            return Labels.ReadingPulls(BoardText.Clean(reading));
        }

        if (_offered is not null)
        {
            return _readPullsFailed is { } failed && string.Equals(failed.Repo, _offered, StringComparison.OrdinalIgnoreCase) ? failed.Text : string.Empty;
        }

        return _github is { Usable: false } stale ? Labels.BoardGithubStale(stale.LastCode) : string.Empty;
    }

    // From the click until the source synced again or says why it can't: then what it serves is the state.
    private bool IsReadingPulls(ComposedBoardView composed)
    {
        if (_readingPulls is not { } reading || !string.Equals(reading.Repo, composed.Board.Repo, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (composed.Github is { } github && (github.LastCode is not null || github.LastSync != reading.Synced))
        {
            _readingPulls = null;
            return false;
        }

        return true;
    }
}
