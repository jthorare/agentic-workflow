using Aw.Kernel;
using Aw.Sindri.Ui.Api.Workshop;

namespace Aw.Sindri.Ui.Api;

/// <summary>The workshop calls (<see cref="ISindriApi"/>, continued; issue 7047).</summary>
internal partial interface ISindriApi
{
    /// <summary>GET /sindri/workplace: the worktree "Try it" starts for what a card shows.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="card">The card's id.</param>
    /// <param name="pr">The pull request it shows, or null.</param>
    /// <param name="sessions">The session refs it shows.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The worktree, empty when there is none; the API's refusal; or SND-UI-002/003.</returns>
    public Task<Result<CardWorkplaceView>> GetWorkplace(Uri api, string card, string? pr, IReadOnlyList<string> sessions, CancellationToken cancellationToken);

    /// <summary>GET /sindri/workshop: how a checkout's app starts and whether a person approved it.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="repo">The repo's name, or null.</param>
    /// <param name="worktree">The worktree's absolute path, or null for the main checkout.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The steps, the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<WorkshopView>> GetWorkshop(Uri api, string? repo, string? worktree, CancellationToken cancellationToken);

    /// <summary>POST /sindri/workshop/approve: a person's yes to the steps they read.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="body">The hash and the checkout.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The approval, the API's refusal (SND-WORKSHOP-003 when the steps changed), or SND-UI-002/003.</returns>
    public Task<Result<WorkshopApprovalView>> ApproveWorkshop(Uri api, ApproveWorkshopBody body, CancellationToken cancellationToken);

    /// <summary>POST /sindri/workshop/start: starts the approved steps and returns at once.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="body">The checkout.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The run, the API's refusal (SND-WORKSHOP-005 without the approval, -006 when a run is open), or SND-UI-002/003.</returns>
    public Task<Result<WorkshopRunView>> StartWorkshop(Uri api, StartWorkshopBody body, CancellationToken cancellationToken);

    /// <summary>GET /sindri/workshop/runs: for each worktree its newest run.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The runs, the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<WorkshopRunList>> ListWorkshopRuns(Uri api, CancellationToken cancellationToken);

    /// <summary>GET /sindri/workshop/runs/{run}: each step, its port and its last lines.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="run">The run's id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The run, the API's refusal (SND-WORKSHOP-007 for an unknown id), or SND-UI-002/003.</returns>
    public Task<Result<WorkshopRunView>> GetWorkshopRun(Uri api, string run, CancellationToken cancellationToken);

    /// <summary>POST /sindri/workshop/runs/{run}/stop: ends the run and everything it started.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="run">The run's id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The run, the API's refusal, or SND-UI-002/003.</returns>
    public Task<Result<WorkshopRunView>> StopWorkshop(Uri api, string run, CancellationToken cancellationToken);

    /// <summary>GET /sindri/workshop/runs/{run}/xray: correlated proxy traffic and local OTLP traces.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="run">The run's id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The X-Ray snapshot, the API's refusal (SND-WORKSHOP-007 for an unknown id), or SND-UI-002/003.</returns>
    public Task<Result<WorkshopXrayView>> GetWorkshopXray(Uri api, string run, CancellationToken cancellationToken);

    /// <summary>GET /sindri/workshop/runs/{run}/bootstrap: owner-only proxy cookie bootstrap handoff.</summary>
    /// <param name="api">The base URL.</param>
    /// <param name="run">The run's id.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The bootstrap handoff, the API's refusal (SND-WORKSHOP-007 for an unknown id, SND-AUTH-002 for non-owners), or SND-UI-002/003.</returns>
    public Task<Result<WorkshopBootstrapView>> GetWorkshopBootstrap(Uri api, string run, CancellationToken cancellationToken);
}
