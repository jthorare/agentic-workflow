using Aw.Kernel.Services;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.PauseWorkflow;
using Aw.Sindri.Features.SkillPush;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Owner controls for active workflow triggers and skill pushes.</summary>
internal static class WorkflowPermissionServiceCollectionExtensions
{
    internal static IServiceCollection AddWorkflowPermissions(this IServiceCollection services) =>
        services
            .AddScoped<IValidator<PauseWorkflowRequest>, AcceptAllValidator<PauseWorkflowRequest>>().AddCommand<PauseWorkflowRequest, PauseWorkflowResponse, PauseWorkflowService>()
            .AddScoped<IValidator<SkillPushRequest>, AcceptAllValidator<SkillPushRequest>>().AddCommand<SkillPushRequest, SkillPushResponse, SkillPushService>();
}
