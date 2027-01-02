using Aw.Kernel;
using Aw.Sindri.Contracts;
using Aw.Sindri.Contracts.Home;

namespace Aw.Sindri.Ui.Api;

/// <summary>The Home read (<see cref="ISindriApi"/>, continued; home spec §8).</summary>
internal partial interface ISindriApi
{
    /// <summary>GET /sindri/home?after=: a page of the rows that need the owner, each group in ranked order.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="after">The cursor of the page before, or null for the first page.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The page, the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<HomeView>> Home(Uri api, string? after, CancellationToken cancellationToken);

    /// <summary>GET /sindri/home?channel=minion&amp;after=: a page of the minion queue, the routine coordination between agents that never shows in the owner's queue.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="after">The cursor of the page before, or null for the first page.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The page, the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<HomeView>> HomeMinion(Uri api, string? after, CancellationToken cancellationToken);

    /// <summary>GET /sindri/home/rows/{id}: one row, with what it asks when it is a decision.</summary>
    public Task<Result<HomeRowOne>> HomeRow(Uri api, string id, CancellationToken cancellationToken);

    /// <summary>POST /sindri/home/rows/{id}/act: settles a decision; never retried.</summary>
    public Task<Result<DecisionActedView>> ActOnDecision(Uri api, string id, DecisionActBody body, CancellationToken cancellationToken);
}
