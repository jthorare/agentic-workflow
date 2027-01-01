using Aw.Kernel.Services;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards.FixProofs;
using Aw.Sindri.Features.Commands;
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
            .AddScoped<ProofRecorder>()
            .AddScoped<ProofRunner>()
            .AddScoped<ProofPulls>()
            .AddScoped<ProofCommitPairs>()
            .AddScoped<IValidator<FreezeProofCheckRequest>, AcceptAllValidator<FreezeProofCheckRequest>>()
            .AddCommand<FreezeProofCheckRequest, FreezeProofCheckResponse, FreezeProofCheckService>()
            .AddScoped<IValidator<GetWorkplaceRequest>, AcceptAllValidator<GetWorkplaceRequest>>()
            .AddQuery<GetWorkplaceRequest, GetWorkplaceResponse, GetWorkplaceService>()
            .AddScoped<IValidator<GetFixProofRequest>, AcceptAllValidator<GetFixProofRequest>>()
            .AddQuery<GetFixProofRequest, GetFixProofResponse, GetFixProofService>()
            .AddScoped<IValidator<GetProofPictureRequest>, AcceptAllValidator<GetProofPictureRequest>>()
            .AddQuery<GetProofPictureRequest, GetProofPictureResponse, GetProofPictureService>()
            .AddJob<ProveFixRequest, ProveFixResult, ProveFixService>(static r => KeyOf(r.Card), static r => r.Proof.Reason);
    }

    // why the fixed word: a word that is no card id could be no job key either, and the job itself says what is wrong with it
    private static JobKey KeyOf(string card) => JobKey.From("proof:" + (BoardCardId.TryFrom(card.Trim(), out var id) ? id.Value : "no-card"));
}
