using Aw.CodeIndex.Core.Embedding;
using Aw.CodeIndex.Core.Facade;
using Aw.CodeIndex.Features.BuildCodeIndex;
using Aw.CodeIndex.Features.EmbedCodeIndex;
using Aw.CodeIndex.Features.FindDuplicates;
using Aw.Kernel.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.CodeIndex.Features;

/// <summary>Registers Aw.CodeIndex.Features's slices: each service, its validator and its decorators (outermost first).</summary>
public static class CodeIndexFeaturesServiceCollectionExtensions
{
    /// <summary>Adds every CodeIndex use case as an IService, and the facade over them. The host registers the ports (TimeProvider) and Infrastructure registers the rest, IRepoHeads among them.</summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddCodeIndexFeatures(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services
            .AddSingleton<StructureWriter>()
            .AddSingleton<EmbeddingsLayer>()
            .AddSingleton<GraphLayer>()
            .AddSingleton<BuildLayers>()
            .AddSingleton<IService<BuildCodeIndexRequest, BuildReport>, BuildCodeIndexService>()
            .AddSingleton<IService<EmbedCodeIndexRequest, EmbedCodeIndexResponse>, EmbedCodeIndexService>()
            .AddSingleton<IService<FindDuplicatesRequest, DuplicatesAnswer>, FindDuplicatesService>()   // the duplicate check (issue 4928): in process, read-only, no model
            .AddSingleton<ICodeIndex, CodeIndexFacade>();
    }
}
