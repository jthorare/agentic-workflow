using Aw.Kernel.Services;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Features.Answers;
using Aw.RemoteLink.Features.ConnectComputer;
using Aw.RemoteLink.Features.DisconnectComputer;
using Aw.RemoteLink.Features.InstallKey;
using Aw.RemoteLink.Features.PairAgain;
using Aw.RemoteLink.Features.RemoveKeyFromComputer;
using Aw.RemoteLink.Features.ResumeComputer;
using Aw.RemoteLink.Features.StartSindri;
using Aw.RemoteLink.Features.SuspendComputer;
using Aw.RemoteLink.Features.TrustComputerChange;
using Aw.RemoteLink.Features.TrustHostKey;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.RemoteLink.Features;

/// <summary>
/// Registers Aw.RemoteLink.Features's slices: each service, its validator and its decorators (outermost first). The ports (<see cref="ISshTransport"/>,
/// <see cref="ILinkHttp"/>, <see cref="ILinkSecrets"/>, <see cref="ILinkKeys"/>) and the <see cref="LinkEnvironment"/> come from the app that composes the link.
/// </summary>
public static class RemoteLinkFeaturesServiceCollectionExtensions
{
    /// <summary>Adds every RemoteLink use case as an IService, and the one <see cref="ComputerLinks"/> they share.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddRemoteLinkFeatures(this IServiceCollection services)
    {
        _ = services
            .AddRemoteLinkAnswers()
            .AddSingleton(static sp => new ComputerLinks(
                new LinkPorts(
                    sp.GetRequiredService<ISshTransport>(),
                    sp.GetRequiredService<ILinkHttp>(),
                    sp.GetRequiredService<ILinkSecrets>(),
                    sp.GetRequiredService<ILinkKeys>(),
                    sp.GetRequiredService<ISindriAnswers>()),
                sp.GetRequiredService<LinkEnvironment>()))
            .AddScoped<ConnectComputerService>()
            .AddScoped<IValidator<ConnectComputerRequest>, ConnectComputerValidator>()
            .AddScoped<IService<ConnectComputerRequest, ConnectComputerResponse>>(static sp =>
                new ValidatingService<ConnectComputerRequest, ConnectComputerResponse>(
                    sp.GetRequiredService<ConnectComputerService>(),
                    sp.GetRequiredService<IValidator<ConnectComputerRequest>>()))
            .AddScoped<IService<TrustHostKeyRequest, TrustHostKeyResponse>, TrustHostKeyService>()
            .AddScoped<IService<TrustComputerChangeRequest, TrustComputerChangeResponse>, TrustComputerChangeService>()
            .AddScoped<IService<InstallKeyRequest, InstallKeyResponse>, InstallKeyService>()
            .AddScoped<IService<StartSindriRequest, StartSindriResponse>, StartSindriService>()
            .AddScoped<IService<PairAgainRequest, PairAgainResponse>, PairAgainService>()
            .AddScoped<IService<RemoveKeyFromComputerRequest, RemoveKeyFromComputerResponse>, RemoveKeyFromComputerService>()
            .AddScoped<IService<ResumeComputerRequest, ResumeComputerResponse>, ResumeComputerService>()
            .AddScoped<IService<SuspendComputerRequest, SuspendComputerResponse>, SuspendComputerService>()
            .AddScoped<IService<DisconnectComputerRequest, DisconnectComputerResponse>, DisconnectComputerService>();
        return services;
    }

    /// <summary>Adds only the reader of what a computer's Sindri prints, for an app that keeps its <see cref="ComputerLink"/> itself.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddRemoteLinkAnswers(this IServiceCollection services) => services.AddSingleton<ISindriAnswers, SindriAnswerParser>();
}
