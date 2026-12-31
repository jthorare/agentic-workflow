using Aw.Hooks.Core.Model;
using Aw.Hooks.Core.Ports;
using Aw.Hooks.Features.Protocol;
using Aw.Hooks.Features.Protocol.Codecs;
using Aw.Hooks.Features.Protocol.Pipeline;
using Aw.Kernel.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Hooks.Features;

/// <summary>Registers protocol codecs, fail-open policy, and hook execution services for 'Aw.Hooks.Features'.</summary>
public static class HooksFeaturesServiceCollectionExtensions
{
    /// <summary>Registers 'Aw.Hooks.Features' services.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same service collection.</returns>
    public static IServiceCollection AddHooksFeatures(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        _ = services.AddSingleton<IHookProtocolCodec, ClaudeCodec>();
        _ = services.AddSingleton<IHookProtocolCodec, CodexCodec>();
        _ = services.AddSingleton<IHookProtocolCodec, CursorCodec>();
        _ = services.AddSingleton<IHookProtocolCodec, AntigravityCodec>();
        _ = services.AddSingleton<ProtocolCodecRegistry>();
        _ = services.AddSingleton<FailOpenPolicy>();
        _ = services.AddScoped<HookObservability>();
        _ = services.AddScoped<HookRuntime>();
        HookPipeline.Register((name, stage, when, run, optional) =>
            services.AddScoped<IHookHandler>(sp => new BuiltinHandler(sp.GetRequiredService<HookRuntime>(),
                sp.GetRequiredService<HookObservability>(), name, stage, when, run, optional)));
        _ = services.AddScoped<IService<DispatchHookRequest, EncodedHookOutput>>(static sp =>
            new DispatchHookService(
                sp.GetRequiredService<ProtocolCodecRegistry>(),
                sp.GetRequiredService<FailOpenPolicy>(),
                sp.GetServices<IHookHandler>(),
                sp.GetRequiredService<IHookFilesystem>(),
                sp.GetRequiredService<HookObservability>()));
        _ = services.AddScoped<IService<ExecHookRequest, EncodedHookOutput>>(static sp =>
            new ExecHookService(
                sp.GetRequiredService<ProtocolCodecRegistry>(),
                sp.GetRequiredService<IHookJsonEngine>(),
                sp.GetRequiredService<IHookFilesystem>(),
                sp.GetRequiredService<IProcessRunner>(),
                sp.GetRequiredService<HookObservability>()));
        return services;
    }
}
