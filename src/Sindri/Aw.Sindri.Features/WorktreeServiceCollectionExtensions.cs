using Aw.Kernel.Services;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.CreateWorktree;
using Aw.Sindri.Features.ListWorktrees;
using Aw.Sindri.Features.RemoveWorktree;
using Aw.Sindri.Features.SweepWorktrees;
using Aw.Sindri.Features.WaitForPullRequest;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers the worktree manager's four services (D13).</summary>
internal static class WorktreeServiceCollectionExtensions
{
    /// <summary>Adds create, list, remove and sweep, and the caller and repo checks they share.</summary>
    /// <param name="services">The collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddWorktreeServices(this IServiceCollection services) => services
        .AddScoped<WorktreeAccess>()
        .AddSingleton<WorktreeRemovals>()   // issue 5497: the trees a remove is deleting; in memory, so a restart starts with none
        .AddScoped<TrackedWorktreeRemoval>()
        .AddSingleton(WorktreeReadLimits.Default)
        .AddScoped<WorktreeReads>()
        .AddScoped<WorktreeFolders>()   // one per list call: it keeps the real paths it resolved
                                        // issue 5042: the list's PR state, from the stored PR records the boards read (AddBoardSlices registers what it reads with)
        .AddScoped<IWorktreePulls, WorktreePullStates>()
        .AddScoped<IWorktreeTracking, WorktreeTracking>()   // issue 5328: create, remove and sweep tell the boards at once
        .AddSingleton<WorktreeCreations>()   // issue 5975: the folders a create is making; in memory, so a restart starts with none
        .AddScoped<WorktreeCreateClaims>()
        // why: git makes the tree outside the gate; WorktreeCreateClaims takes it around the claim and the record's write (issue 5975)
        .AddScoped<IValidator<CreateWorktreeRequest>, AcceptAllValidator<CreateWorktreeRequest>>()
        .AddUngatedCommand<CreateWorktreeRequest, WorktreeView, CreateWorktreeService>()
        .AddScoped<IValidator<ListWorktreesRequest>, AcceptAllValidator<ListWorktreesRequest>>()
        .AddQuery<ListWorktreesRequest, ListWorktreesResponse, ListWorktreesService>()
        // #5511 PR 1: MCP pr_wait
        .AddScoped<IValidator<WaitForPullRequestRequest>, AcceptAllValidator<WaitForPullRequestRequest>>()
        .AddQuery<WaitForPullRequestRequest, WaitForPullRequestResponse, WaitForPullRequestService>()
        // why: git deletes outside the gate; TrackedWorktreeRemoval takes it around its two writes (issue 5497)
        .AddScoped<IValidator<RemoveWorktreeRequest>, AcceptAllValidator<RemoveWorktreeRequest>>()
        .AddUngatedCommand<RemoveWorktreeRequest, RemovedManagedWorktree, RemoveWorktreeService>()
        .AddScoped<IValidator<SweepWorktreesRequest>, AcceptAllValidator<SweepWorktreesRequest>>()
        .AddUngatedCommand<SweepWorktreesRequest, SweepWorktreesResponse, SweepWorktreesService>();
}
