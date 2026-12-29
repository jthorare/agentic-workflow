using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Secrets;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Profile;
using Aw.Sindri.Infrastructure.Secrets;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Infrastructure.Registration;

/// <summary>The secret writers and prompts.</summary>
public static partial class SindriInfrastructureServiceCollectionExtensions
{
    private static IServiceCollection AddSecretInfrastructure(this IServiceCollection services)
        => services
            .AddSingleton<ISindriHome, SettingsSindriHome>()
            .AddSingleton<ISecretWriter>(static sp => new KeychainSecretWriter(new ProcessToolRunner(), sp.GetRequiredService<ISindriHome>(), remembered: sp.GetRequiredService<ISecretPointers>()))   // the key into the OS store, else an owner-only file
            .AddSingleton(static sp => new TokenHttp(sp.GetRequiredService<ISecretPointers>()))
            .AddSingleton<YamlSourceTokenProfileWriter>()
            .AddSingleton<ISourceTokenProfileWriter>(static sp => sp.GetRequiredService<YamlSourceTokenProfileWriter>())
            .AddSingleton<ILinearWriteTokenWriter>(static sp => sp.GetRequiredService<YamlSourceTokenProfileWriter>())
            .AddSingleton<ILinearProfileEditCheck>(static sp => sp.GetRequiredService<YamlSourceTokenProfileWriter>())
            .AddSingleton<ISecretPrompts, TerminalSecretPrompts>();                                       // the owner at the terminal, no echo for the token                      // the source pointer line in the live profile

    private static HttpClient NoRedirectClient(IServiceProvider services) => services.GetRequiredService<TokenHttp>().DirectClient();

    private static HttpClient RedirectingClient(IServiceProvider services) => services.GetRequiredService<TokenHttp>().FollowingClient();

    /// <summary>
    /// Makes the secret-pointer resolver (env:, file:, keychain:, op:) over <paramref name="environment"/>, for Composition to
    /// build before the container exists (context spec §4 "Secrets"). It remembers the keychain's answers for a short time, so a process makes ONE and shares it.
    /// </summary>
    /// <param name="environment">Reads an env: pointer's variable. Nothing else is read from it.</param>
    /// <param name="clock">Times how long a keychain answer is remembered.</param>
    /// <returns>The resolver.</returns>
    public static ISecretPointers CreateSecretPointers(Func<string, string?> environment, TimeProvider clock)
        => new PointerSecrets(environment, new ProcessToolRunner(), clock: clock);
}
