using Aw.Kernel.Services;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Scheduling;
using Aw.Sindri.Features.Boards.FixProofs;
using Aw.Sindri.Features.Commands;
using Aw.Sindri.Features.ExpireProofImages;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Features;

/// <summary>Registers the proof of a repair (issue 7049): hand in a check, prove, and read.</summary>
internal static class FixProofServiceCollectionExtensions
{
    /// <summary>Adds the slices. A proof is a job keyed by its card: one at a time.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    internal static IServiceCollection AddFixProofs(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services
            .AddScoped<CardWorkplaces>()
            .AddScoped<IScheduledService, ExpireProofImagesService>()
            .AddSingleton(ExpireProofImagesService.BuiltIn)   // runs without a profile entry
            .AddScoped<ProofRecorder>()
            .AddScoped<ProofRunner>()
            .AddScoped<ProofPulls>()
            .AddScoped<ProofCommitPairs>()
            .AddScoped<ProofTargets>()
            .AddScoped<ProofPackRecorder>()
            .AddScoped<CardProofGate>()
            // 'proof_evaluate': the engine's blocks are singletons, the proof services are scoped
            .AddSingleton<IProofGatePort>(static sp =>
                new ScopedProofGatePort((card, head, run, ct) =>
                    BoardsServiceCollectionExtensions.InBoardScope(sp, (CardProofGate gate) => gate.Evaluate(card, head, run, ct))))
            .AddScoped<IValidator<IngestProofPackRequest>, AcceptAllValidator<IngestProofPackRequest>>()
            // ungated: it asks GitHub and waits on the card's lock
            .AddUngatedCommand<IngestProofPackRequest, ProveFixResult, IngestProofPackService>()
            .AddScoped<BoardProofLedger>()
            // ungated: the first asks GitHub, the second copies pictures, and both wait on the card's lock
            .AddScoped<IValidator<SetCardProofPolicyRequest>, AcceptAllValidator<SetCardProofPolicyRequest>>()
            .AddUngatedCommand<SetCardProofPolicyRequest, SetCardProofPolicyResponse, SetCardProofPolicyService>()
            .AddScoped<IValidator<AcceptProofBaselineRequest>, AcceptAllValidator<AcceptProofBaselineRequest>>()
            .AddUngatedCommand<AcceptProofBaselineRequest, AcceptProofBaselineResponse, AcceptProofBaselineService>()
            .AddScoped<IValidator<FreezeProofCheckRequest>, AcceptAllValidator<FreezeProofCheckRequest>>()
            .AddCommand<FreezeProofCheckRequest, FreezeProofCheckResponse, FreezeProofCheckService>()
            .AddScoped<IValidator<GetFixProofRequest>, AcceptAllValidator<GetFixProofRequest>>()
            .AddQuery<GetFixProofRequest, GetFixProofResponse, GetFixProofService>()
            .AddScoped<IValidator<GetProofPictureRequest>, AcceptAllValidator<GetProofPictureRequest>>()
            .AddQuery<GetProofPictureRequest, GetProofPictureResponse, GetProofPictureService>()
            .AddJob<ProveFixRequest, ProveFixResult, ProveFixService>(static r => KeyOf(r.Card), static r => r.Proof.Reason)
            .AddJob<RunBoardProofRequest, ProveFixResult, DeterministicProofRunner>(static r => KeyOf(r.Card), static r => r.Proof.Reason);
    }

    // why the fixed word: a word that is no card id could be no job key either, and the job itself says what is wrong with it
    private static JobKey KeyOf(string card) => JobKey.From("proof:" + (BoardCardId.TryFrom(card.Trim(), out var id) ? id.Value : "no-card"));
}
