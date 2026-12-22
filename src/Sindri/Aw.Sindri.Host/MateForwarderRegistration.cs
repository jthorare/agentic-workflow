namespace Aw.Sindri.Host;

/// <summary>Registers the Mate forwarder (Boards PR 8): one instance, as the <see cref="Core.Mate.IMateForwarder"/> port and as a hosted service that stops its listener on shutdown.</summary>
internal static class MateForwarderRegistration
{
    /// <summary>Adds the forwarder; it listens only once the Mate starts.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddMateForwarder(this IServiceCollection services) => services
        .AddSingleton<MateForwarderService>()
        .AddSingleton<Core.Mate.IMateForwarder>(static sp => sp.GetRequiredService<MateForwarderService>())
        .AddHostedService(static sp => sp.GetRequiredService<MateForwarderService>());
}
