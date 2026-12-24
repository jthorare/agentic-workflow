using Aw.Kernel.Services;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.Missions;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>The mission routes' services; each is the contract's stub until W26. Approve, resume and cancel check the owner already.</summary>
internal static class MissionsServiceCollectionExtensions
{
    internal static IServiceCollection AddMissionServices(this IServiceCollection services) =>
        services
            .AddScoped<IValidator<ListMissionsRequest>, AcceptAllValidator<ListMissionsRequest>>().AddQuery<ListMissionsRequest, ListMissionsResponse, UnbuiltMissionService<ListMissionsRequest, ListMissionsResponse>>()
            .AddScoped<IValidator<GetMissionRequest>, AcceptAllValidator<GetMissionRequest>>().AddQuery<GetMissionRequest, MissionResponse, UnbuiltMissionService<GetMissionRequest, MissionResponse>>()
            .AddScoped<IValidator<ApproveMissionRequest>, AcceptAllValidator<ApproveMissionRequest>>().AddCommand<ApproveMissionRequest, MissionResponse, UnbuiltOwnerMissionService<ApproveMissionRequest, MissionResponse>>()
            .AddScoped<IValidator<PauseMissionRequest>, AcceptAllValidator<PauseMissionRequest>>().AddCommand<PauseMissionRequest, MissionResponse, UnbuiltMissionService<PauseMissionRequest, MissionResponse>>()
            .AddScoped<IValidator<ResumeMissionRequest>, AcceptAllValidator<ResumeMissionRequest>>().AddCommand<ResumeMissionRequest, MissionResponse, UnbuiltOwnerMissionService<ResumeMissionRequest, MissionResponse>>()
            .AddScoped<IValidator<CancelMissionRequest>, AcceptAllValidator<CancelMissionRequest>>().AddCommand<CancelMissionRequest, MissionResponse, UnbuiltOwnerMissionService<CancelMissionRequest, MissionResponse>>()
            .AddScoped<IValidator<RetryMissionStageRequest>, AcceptAllValidator<RetryMissionStageRequest>>().AddCommand<RetryMissionStageRequest, MissionResponse, UnbuiltMissionService<RetryMissionStageRequest, MissionResponse>>()
            .AddScoped<IValidator<SetMissionMergeRequest>, AcceptAllValidator<SetMissionMergeRequest>>().AddCommand<SetMissionMergeRequest, MissionResponse, UnbuiltMissionService<SetMissionMergeRequest, MissionResponse>>();
}
