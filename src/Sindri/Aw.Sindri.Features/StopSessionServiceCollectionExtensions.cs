using Aw.Kernel.Services;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.StopSession;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>The stop of one agent and the read that names what would end with it (issue 7150).</summary>
internal static class StopSessionServiceCollectionExtensions
{
    internal static IServiceCollection AddStopSession(this IServiceCollection services) => services
        .AddScoped<StoppableSessions>()
        .AddScoped<IValidator<StopSessionRequest>, AcceptAllValidator<StopSessionRequest>>().AddCommand<StopSessionRequest, StopSessionResponse, StopSessionService>()
        .AddScoped<IValidator<GetSessionCommandsRequest>, AcceptAllValidator<GetSessionCommandsRequest>>().AddQuery<GetSessionCommandsRequest, GetSessionCommandsResponse, GetSessionCommandsService>();
}
