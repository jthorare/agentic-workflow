using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.FixProofs;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Infrastructure.Evidence;
using Aw.Sindri.Infrastructure.FixProofs;
using Aw.Sindri.Infrastructure.Processes;
using Aw.Sindri.Infrastructure.Sandbox.Launch;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Infrastructure.Registration;

/// <summary>The adapters of the proof of a repair (issue 7049).</summary>
internal static class FixProofServiceCollectionExtensions
{
    internal static IServiceCollection AddFixProofAdapters(this IServiceCollection services, Func<string, string?> environment)
    {
        return services
            .AddSingleton<ProofAttestationKey>()
            .AddSingleton<IProofPacks, FileProofPacks>()
            .AddSingleton<IProofBaselines, FileProofBaselines>()
            .AddSingleton(static sp => new ProofProcess(new ProcessToolRunner(), sp.GetRequiredService<ITextScrubber>()))
            .AddSingleton<PairedBenchmarkCommand>()
            .AddSingleton<IProofCommands, CheckoutProofCommands>()
            .AddSingleton<IProofStore, FileProofStore>()
            .AddSingleton<IProofImages>(sp => new ProofArtifactRetention(sp.GetRequiredService<ISindriHome>(),
                BoxHostFacts.StateDir(environment, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),
                sp.GetRequiredService<ILogger<ProofArtifactRetention>>()))
            .AddSingleton<IProofGit, ProofGit>()
            .AddSingleton<IProofCommits>(static _ => new GitProofCommits(new ProcessToolRunner()))
            .AddSingleton<IProofChecks>(sp =>
                new UiEvidenceProofChecks(sp.GetRequiredService<ISindriHome>(), UiEvidenceBinary.Locate(environment, Environment.ProcessPath),
                    new ProcessToolRunner(), sp.GetRequiredService<ITextScrubber>()));
    }
}
