using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>What the New agent form's warning about running sessions is made of (<see cref="ShellViewModel"/>, continued; issue 6113).</summary>
internal sealed partial class ShellViewModel
{
    // SND-SESSION-001, a source that failed: the only problem row that means the list may miss sessions. Others last for days (launcher.json, a test override).
    private const string SourceFailed = "SND-SESSION-001";

    private int _similarReads;
    private int _similarOpened;   // the read the latest open asked for: an older one is of an earlier open
    private int _similarTaken;    // the newest read the form has taken

    /// <summary>The latest read for the warning; an earlier one is still the task it was when it started.</summary>
    internal Task SimilarRead { get; private set; } = Task.CompletedTask;

    private void WireSimilar(NewAgentFormViewModel form)
    {
        form.SessionRequested += (_, e) => Navigate(e.Link);
        form.SimilarStale += (_, _) =>
        {
            _similarOpened = _similarReads + 1;
            SimilarRead = ReadSimilar(form, opening: true, CancellationToken.None);
        };
        // why: a session starts or ends while the form is open (events), or with no event at all (the beat); a closed form reads nothing
        Health.FollowOnBeat((_, token) => IsWatched(form) ? SimilarRead = ReadSimilar(form, opening: false, token) : Task.CompletedTask);
    }

    // not while a start runs: the session it makes is the person's own, not a similar one
    private static bool IsWatched(NewAgentFormViewModel form) => form is { IsOpen: true, IsStarting: false };

    // The live sessions and every board's cards, on their own: a failed setup read does not stop it, and a read that fails only costs the warning.
    private async Task ReadSimilar(NewAgentFormViewModel form, bool opening, CancellationToken cancellationToken)
    {
        if (Health.ApiUrl() is not { } url)
        {
            return;
        }

        var read = ++_similarReads;
        var sessions = await _api.Sessions(url, new SessionQuery(), cancellationToken).ConfigureAwait(true);
        if (!sessions.IsSuccess)
        {
            return;
        }

        var partial = sessions.Value.Problems.Any(p => string.Equals(p.Code, SourceFailed, StringComparison.Ordinal));
        (IReadOnlyList<ComposedBoardView> Boards, IReadOnlyList<string> Failed)? boards = ([], []);
        if (sessions.Value.Sessions.Count > 0 || partial)
        {
            boards = await ReadBoards(url, opening, cancellationToken).ConfigureAwait(true);
        }

        // no list of boards: the rows of the last good read stay. A read is dropped when the form opened again after it was asked, or a newer one is already in;
        // one that only was asked later, and may still wait for its turn, throws nothing away
        if (boards is { } taken && read >= _similarOpened && read > _similarTaken && IsWatched(form))
        {
            _similarTaken = read;
            form.Similar.Take(taken.Boards, sessions.Value.Sessions, taken.Failed, partial);
        }
    }

    // Every board's cards, a few reads at a time (InTurn; the read an open form waits for takes no turn), and the boards whose read failed; null when the list of boards can't be read.
    private async Task<(IReadOnlyList<ComposedBoardView> Boards, IReadOnlyList<string> Failed)?> ReadBoards(Uri url, bool opening, CancellationToken cancellationToken)
    {
        var list = await _api.ListBoards(url, cancellationToken).ConfigureAwait(true);
        if (!list.IsSuccess)
        {
            return null;
        }

        var ids = (list.Value.Boards ?? []).Select(b => b.Id).ToList();
        var reads = await Task.WhenAll(ids.Select(id => Health.InTurn(() => _api.GetBoard(url, id, cancellationToken), shown: opening))).ConfigureAwait(true);
        return ([.. reads.Where(r => r.IsSuccess).Select(r => r.Value.Board).OfType<ComposedBoardView>()], [.. ids.Where((_, i) => !reads[i].IsSuccess)]);
    }
}
