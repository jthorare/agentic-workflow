using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Resume;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.WorkflowResume;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Aw.Sindri.Features;

/// <summary>Registers the exact-once workflow resume slice and crash-recovery reconciler (issue 5252).</summary>
internal static class WorkflowResumeServiceCollectionExtensions
{
    public static IServiceCollection AddWorkflowResume(this IServiceCollection services)
    {
        _ = services
            .AddSingleton<WorkflowResumeDeliveryGate>()
            .AddSingleton<WorkflowResumeLedgerCursor>()
            .AddScoped<WorkflowResumeLedger>()
            .AddScoped<WorkflowResumeGuards>()
            .AddScoped<WorkflowResumeDeliverer>()
            .AddScoped<IWorkflowResumeReconciler, WorkflowResumeReconciler>()
            .AddScoped<IValidator<ResumeWorkflowRequest>, AcceptAllValidator<ResumeWorkflowRequest>>()
            .AddCommand<ResumeWorkflowRequest, ResumeWorkflowResponse, ResumeWorkflowService>();
        services.TryAddSingleton<IWorkflowResumeSwitch, DefaultWorkflowResumeSwitch>();
        services.TryAddSingleton<IWorktreeBranchReader, ViewWorktreeBranchReader>();
        return services;
    }

    private sealed class DefaultWorkflowResumeSwitch : IWorkflowResumeSwitch
    {
        public bool Off => false;
    }

    private sealed class ViewWorktreeBranchReader : IWorktreeBranchReader
    {
        public ValueTask<Result<string?>> CurrentBranch(WorktreeRow worktree, CancellationToken cancellationToken) =>
            ValueTask.FromResult<Result<string?>>(worktree.Branch);
    }
}
