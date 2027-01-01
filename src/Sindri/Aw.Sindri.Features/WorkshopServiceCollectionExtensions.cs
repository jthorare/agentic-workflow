using Aw.Kernel.Services;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Features.ApproveWorkshop;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.DraftWorkshop;
using Aw.Sindri.Features.GetWorkshop;
using Aw.Sindri.Features.GetWorkshopBootstrap;
using Aw.Sindri.Features.GetWorkshopRun;
using Aw.Sindri.Features.GetWorkshopXray;
using Aw.Sindri.Features.ListWorkshopRuns;
using Aw.Sindri.Features.StartWorkshop;
using Aw.Sindri.Features.StopWorkshop;
using Aw.Sindri.Features.WriteWorkshopDraft;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers the workshop slices (issue 7047).</summary>
internal static class WorkshopServiceCollectionExtensions
{
    /// <summary>Adds the read and the approval of a repo's start steps, and the start, reads and stop of its app.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddWorkshop(this IServiceCollection services) => services
        .AddScoped<WorkshopWorktrees>().AddScoped<WorkshopStarts>()
        .AddScoped<IValidator<GetWorkshopRequest>, AcceptAllValidator<GetWorkshopRequest>>()
        .AddQuery<GetWorkshopRequest, GetWorkshopResponse, GetWorkshopService>()
        .AddScoped<IValidator<ApproveWorkshopRequest>, AcceptAllValidator<ApproveWorkshopRequest>>()
        .AddCommand<ApproveWorkshopRequest, WorkshopApproval, ApproveWorkshopService>()
        .AddScoped<IValidator<ListWorkshopRunsRequest>, AcceptAllValidator<ListWorkshopRunsRequest>>()
        .AddQuery<ListWorkshopRunsRequest, ListWorkshopRunsResponse, ListWorkshopRunsService>()
        .AddScoped<IValidator<GetWorkshopRunRequest>, AcceptAllValidator<GetWorkshopRunRequest>>()
        .AddQuery<GetWorkshopRunRequest, WorkshopRun, GetWorkshopRunService>()
        .AddScoped<IValidator<GetWorkshopXrayRequest>, AcceptAllValidator<GetWorkshopXrayRequest>>()
        .AddQuery<GetWorkshopXrayRequest, GetWorkshopXrayResponse, GetWorkshopXrayService>()
        .AddScoped<IValidator<GetWorkshopBootstrapRequest>, AcceptAllValidator<GetWorkshopBootstrapRequest>>()
        .AddQuery<GetWorkshopBootstrapRequest, GetWorkshopBootstrapResponse, GetWorkshopBootstrapService>()
        .AddScoped<IValidator<StartWorkshopRequest>, AcceptAllValidator<StartWorkshopRequest>>()
        .AddCommand<StartWorkshopRequest, WorkshopRun, StartWorkshopService>()
        .AddScoped<IValidator<StopWorkshopRequest>, AcceptAllValidator<StopWorkshopRequest>>()
        .AddCommand<StopWorkshopRequest, WorkshopRun, StopWorkshopService>()
        .AddScoped<IValidator<DraftWorkshopRequest>, AcceptAllValidator<DraftWorkshopRequest>>()
        .AddQuery<DraftWorkshopRequest, DraftWorkshopResponse, DraftWorkshopService>()
        .AddScoped<IValidator<WriteWorkshopDraftRequest>, AcceptAllValidator<WriteWorkshopDraftRequest>>()
        .AddCommand<WriteWorkshopDraftRequest, WriteWorkshopDraftResponse, WriteWorkshopDraftService>();
}
