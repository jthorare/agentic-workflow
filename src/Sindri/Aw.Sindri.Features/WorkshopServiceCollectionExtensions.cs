using Aw.Kernel.Services;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Features.ApproveWorkshop;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.DraftWorkshop;
using Aw.Sindri.Features.GetWorkshop;
using Aw.Sindri.Features.WriteWorkshopDraft;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers the workshop slices (issue 7047).</summary>
internal static class WorkshopServiceCollectionExtensions
{
    /// <summary>Adds the read and the approval of a repo's start steps.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddWorkshop(this IServiceCollection services) => services
        .AddScoped<WorkshopWorktrees>().AddScoped<WorkshopStarts>()
        .AddScoped<IValidator<GetWorkshopRequest>, AcceptAllValidator<GetWorkshopRequest>>().AddQuery<GetWorkshopRequest, GetWorkshopResponse, GetWorkshopService>()
        .AddScoped<IValidator<ApproveWorkshopRequest>, AcceptAllValidator<ApproveWorkshopRequest>>().AddCommand<ApproveWorkshopRequest, WorkshopApproval, ApproveWorkshopService>()
        .AddScoped<IValidator<DraftWorkshopRequest>, AcceptAllValidator<DraftWorkshopRequest>>().AddQuery<DraftWorkshopRequest, DraftWorkshopResponse, DraftWorkshopService>()
        .AddScoped<IValidator<WriteWorkshopDraftRequest>, AcceptAllValidator<WriteWorkshopDraftRequest>>().AddCommand<WriteWorkshopDraftRequest, WriteWorkshopDraftResponse, WriteWorkshopDraftService>();
}
