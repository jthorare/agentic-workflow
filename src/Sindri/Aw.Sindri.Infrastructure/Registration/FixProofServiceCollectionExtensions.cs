using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Infrastructure.Evidence;
using Aw.Sindri.Infrastructure.FixProofs;
using Aw.Sindri.Infrastructure.Processes;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Infrastructure.Registration;

/// <summary>The adapters of the proof of a repair (issue 7049).</summary>
internal static class FixProofServiceCollectionExtensions
{
    internal static IServiceCollection AddFixProofAdapters(this IServiceCollection services, Func<string, string?> environment)
    {
        return services
            .AddScoped<IProofApps, WorkshopProofApps>()
            .AddSingleton<ProofAttestationKey>()
            .AddSingleton<IProofPacks, FileProofPacks>()
            .AddSingleton<IProofCommands>(static sp => new CheckoutProofCommands(sp.GetRequiredService<ISindriHome>(), new ProcessToolRunner()))
            .AddSingleton<IProofStore, FileProofStore>()
            .AddSingleton<IProofCommits>(static _ => new GitProofCommits(new ProcessToolRunner()))
            .AddSingleton<IProofChecks>(sp =>
                new UiEvidenceProofChecks(sp.GetRequiredService<ISindriHome>(), UiEvidenceBinary.Locate(environment, Environment.ProcessPath),
                    new ProcessToolRunner(), sp.GetRequiredService<ITextScrubber>()));
    }
}
