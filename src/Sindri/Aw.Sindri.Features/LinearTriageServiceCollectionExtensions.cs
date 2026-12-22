using Aw.Kernel.Services;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.LinearIssues;
using Aw.Sindri.Features.PollConnections;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers the Linear triage queue, triage actions, on-call toggle and on-call intake (#5249).</summary>
internal static class LinearTriageServiceCollectionExtensions
{
    internal static IServiceCollection AddLinearTriage(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services
            .AddScoped<IValidator<GetLinearTriageRequest>, AcceptAllValidator<GetLinearTriageRequest>>()
            .AddQuery<GetLinearTriageRequest, GetLinearTriageResponse, GetLinearTriageService>()
            .AddScoped<IValidator<ActLinearTriageRequest>, AcceptAllValidator<ActLinearTriageRequest>>()
            .AddCommand<ActLinearTriageRequest, ActLinearTriageResponse, ActLinearTriageService>()
            .AddScoped<IValidator<SetLinearTriageOnCallRequest>, AcceptAllValidator<SetLinearTriageOnCallRequest>>()
            .AddCommand<SetLinearTriageOnCallRequest, SetLinearTriageOnCallResponse, SetLinearTriageOnCallService>()
            .AddScoped<LinearTriageWriter>()
            .AddScoped<LinearTriageWorkflowStarter>()
            .AddScoped<LinearTriageDispatcher>()
            .AddScoped<OnCallEscalator>()
            .AddScoped<OnCallIntakeRuntime>()
            .AddScoped<OnCallTriageIntake>();
    }
}
