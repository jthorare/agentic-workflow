using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.PhonePush;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Infrastructure.PhonePush;

/// <summary>Registers the sender to Apple and its doctor line.</summary>
internal static class PhonePushServiceCollectionExtensions
{
    internal static IServiceCollection AddPhonePush(this IServiceCollection services) => services
        .AddSingleton(static sp => new ApplePushKeys(Folder(sp)))
        .AddSingleton(static sp => new ApplePushRefusal(Folder(sp)))
        .AddSingleton<IPhonePush>(static sp => new ApplePush(sp.GetRequiredService<ApplePushKeys>(),
            sp.GetRequiredService<ApplePushRefusal>(), Client(), ApplePushHosts.Apple, sp.GetRequiredService<TimeProvider>()))
        .AddScoped<IDoctorChecks, PushDoctorChecks>();

    private static string Folder(IServiceProvider services) => Path.Combine(services.GetRequiredService<SindriSettings>().Home, "apns");

    // why: one client for the life of serve, so sends close together share a connection; an idle one closes, and every one is renewed within an hour for DNS changes
#pragma warning disable CA2000 // the client owns the handler and disposes it
    private static HttpClient Client() =>
        new(new SocketsHttpHandler { AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.FromHours(1) }) { Timeout = TimeSpan.FromSeconds(30) };
#pragma warning restore CA2000
}
