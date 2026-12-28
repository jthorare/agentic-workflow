using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.ViewModels.Agents;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>What the New agent form's warning about running sessions is made of (<see cref="ShellViewModel"/>, continued; issue 6113).</summary>
internal sealed partial class ShellViewModel
{
    private int _similarReads;

    /// <summary>The latest read for the warning; an earlier one is still the task it was when it started.</summary>
    internal Task SimilarRead { get; private set; } = Task.CompletedTask;

    private void WireSimilar(NewAgentFormViewModel form)
    {
        form.SessionRequested += (_, e) => Navigate(e.Link);
        form.SimilarStale += (_, _) => SimilarRead = ReadSimilar(form, CancellationToken.None);
        // why: a session starts or ends while the form is open (events), or with no event at all (the beat); a closed form reads nothing
        Health.FollowOnBeat((_, token) => IsWatched(form) ? SimilarRead = ReadSimilar(form, token) : Task.CompletedTask);
    }

    // not while a start runs: the session it makes is the person's own, not a similar one
    private static bool IsWatched(NewAgentFormViewModel form) => form is { IsOpen: true, IsStarting: false };

    // The live sessions and every board's cards, on their own: a failed setup read does not stop it, and a read that fails only costs the warning.
    private async Task ReadSimilar(NewAgentFormViewModel form, CancellationToken cancellationToken)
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

        IReadOnlyList<ComposedBoardView> boards = [];
        if (sessions.Value.Sessions.Count > 0)
        {
            var list = await _api.ListBoards(url, cancellationToken).ConfigureAwait(true);
            if (!list.IsSuccess)
            {
                return;   // the rows of the last good read stay
            }

            var reads = await Task.WhenAll((list.Value.Boards ?? []).Select(b => _api.GetBoard(url, b.Id, cancellationToken))).ConfigureAwait(true);
            boards = [.. reads.Where(b => b.IsSuccess).Select(b => b.Value.Board).OfType<ComposedBoardView>()];
        }

        if (read == _similarReads && IsWatched(form))   // a later read has asked again: its answer is the one that counts
        {
            form.Similar.Take(boards, sessions.Value.Sessions);
        }
    }
}
