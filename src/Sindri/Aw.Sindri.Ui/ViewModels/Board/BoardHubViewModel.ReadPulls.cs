using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Contracts.Reviews;

namespace Aw.Sindri.Ui.ViewModels.Board;

/// <summary>The board's GitHub control (<see cref="BoardHubViewModel"/>, continued): connect GitHub, or read the board's repo once GitHub is connected, and the line beside it.</summary>
internal sealed partial class BoardHubViewModel
{
    // the codes of a GitHub token that was refused or must be signed in again
    private static readonly HashSet<string> _signInCodes = new(StringComparer.Ordinal) { "AW-CONNECTORS-002", "AW-CONNECTORS-007", "SND-REVIEW-009" };

    private bool _added;   // this window added a repo, which it could only do with GitHub connected: one source for every board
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
                (_added, _readingPulls, _readPullsFailed) = (true, (repo, synced), null);
            }

            await Refresh(url, cancellationToken).ConfigureAwait(true);
        }
        finally
        {
            _addingRepo = false;
        }
    }

    // The call to action takes the place of the radar's menu item, the only control that turns the filter off, so the filter goes off with it.
    private void ShowSource(ComposedBoardView composed)
    {
        _github = composed.Github;
        PullsSkipped = BoardText.Clean(composed.PullsSkipped);
        var reading = IsReadingPulls(composed);
        _offered = reading ? null : composed.ReadPulls;
        ShowsConnect = _offered is not null || (!reading && !IsConnected());
        ConnectText = _offered is { } repo ? Labels.ReadPulls(BoardText.Clean(repo)) : Labels.BoardConnectGithub;
        // why: a source that synced once stays "usable" after a later sync fails (#5972); the time cap is not a failure
        _radarStale = _github is { Usable: true, LastCode: { } code } && !IsCap(code);
        SourceText = SourceLine(reading ? composed.Board.Repo : null);
        if (ShowsConnect)
        {
            SetRadar(on: false);
        }

        Changed(nameof(ShowsRadarPill));
    }

    // why: a read that ran out of time goes on at the next sync, so GitHub answered; a repo added here needed a connection
    private bool IsConnected() =>
        _github is { Usable: true } || IsCap(_github?.LastCode)
        || (_added && !_signInCodes.Contains(_github?.LastCode ?? string.Empty));

    private static bool IsCap(string? code) => string.Equals(code, Labels.ContextCapCode, StringComparison.Ordinal);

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

        return _github is { } github && ((!github.Usable && !IsCap(github.LastCode)) || _radarStale) ? Labels.BoardGithubStale(github.LastCode) : string.Empty;
    }

    // From the click until the source synced again or says why it can't: then what it serves is the state.
    // why: a read that ran out of time records its end time too, and goes on at the next sync
    private bool IsReadingPulls(ComposedBoardView composed)
    {
        if (_readingPulls is not { } reading || !string.Equals(reading.Repo, composed.Board.Repo, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (composed.Github is { } github && !IsCap(github.LastCode) && (github.LastCode is not null || github.LastSync != reading.Synced))
        {
            _readingPulls = null;
            return false;
        }

        return true;
    }
}
