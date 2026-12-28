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
    }

    // The live sessions and every board's cards, on their own: a failed setup read does not stop it, and a read that fails only costs the warning.
    private async Task ReadSimilar(NewAgentFormViewModel form, CancellationToken cancellationToken)
    {
        if (Health.ApiUrl() is not { } url)
        {
            return;
        }

        var read = ++_similarReads;
        var sessions = await _api.Sessions(url, new SessionQuery(), cancellationToken).ConfigureAwait(true);
        if (!sessions.IsSuccess || sessions.Value.Sessions.Count == 0)
        {
            return;
        }

        var list = await _api.ListBoards(url, cancellationToken).ConfigureAwait(true);
        var reads = list.IsSuccess ? (list.Value.Boards ?? []).Select(b => _api.GetBoard(url, b.Id, cancellationToken)).ToList() : [];
        var boards = await Task.WhenAll(reads).ConfigureAwait(true);
        if (read == _similarReads)   // a later open has asked again: its answer is the one that counts
        {
            form.Similar.Take([.. boards.Where(b => b.IsSuccess).Select(b => b.Value.Board).OfType<ComposedBoardView>()], sessions.Value.Sessions);
        }
    }
}
