using Aw.Context.Core.Code;
using Aw.Context.Core.Concepts;
using Aw.Context.Core.ConceptScan;
using Aw.Context.Core.ConceptSynthesis;
using Aw.Context.Core.Docs;
using Aw.Context.Core.Engine;
using Aw.Context.Core.Eval;
using Aw.Context.Core.Eval.Backtest;
using Aw.Context.Core.Extract;
using Aw.Context.Core.History;
using Aw.Context.Core.Library;
using Aw.Context.Core.Linear;
using Aw.Context.Core.Linking;
using Aw.Context.Core.Map;
using Aw.Context.Core.Proposals;
using Aw.Context.Core.Records;
using Aw.Context.Core.Review;
using Aw.Context.Core.ScopeGraph;
using Aw.Context.Core.Search;
using Aw.Context.Core.Sync;
using Aw.Context.Core.Trust;
using Aw.Context.Core.Vectors;
using Aw.Context.Infrastructure.ConceptAnswers;
using Aw.Context.Infrastructure.ConceptScan;
using Aw.Context.Infrastructure.ConceptSynthesis;
using Aw.Context.Infrastructure.Docs;
using Aw.Context.Infrastructure.Eval;
using Aw.Context.Infrastructure.Extract;
using Aw.Context.Infrastructure.Git;
using Aw.Context.Infrastructure.Graph;
using Aw.Context.Infrastructure.Intent;
using Aw.Context.Infrastructure.Labeling;
using Aw.Context.Infrastructure.Linear;
using Aw.Context.Infrastructure.Map;
using Aw.Context.Infrastructure.Records;
using Aw.Context.Infrastructure.Review;
using Aw.Context.Infrastructure.ScopeRuns;
using Aw.Context.Infrastructure.Scrubbing;
using Aw.Context.Infrastructure.Search;
using Aw.Context.Infrastructure.Sources;
using Aw.Context.Infrastructure.Store;
using Aw.Context.Infrastructure.Vectors;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Aw.Context.Infrastructure;

/// <summary>Registers Aw.Context.Infrastructure's adapters and settings. A second technology for a port gets its own AddContext&lt;Tech&gt;Infrastructure method.</summary>
public static class ContextInfrastructureServiceCollectionExtensions
{
    /// <summary>
    /// Adds the context store (context.db under $AW_SINDRI_HOME/context), git, the repo-docs index and source catalog,
    /// the scrubber factory over Aw.Redaction (each call's scrubbers carry the profile's extra patterns), the graph store,
    /// the map file reader, the exports folder, the probe file reader and the probe reports folder, and the factory of the native linear source from its settings. The linear source reads its key by calling
    /// <paramref name="environment"/> with the settings' pointer text (Sindri's Composition wraps the environment so
    /// pointers resolve there). Needs a TimeProvider, ILogger and the host's AwJson options (a JsonSerializerOptions
    /// singleton whose context holds the map types), all registered by the host.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="environment">Reads an environment variable (Environment.GetEnvironmentVariable in Program.cs, a lambda in tests).</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddContextInfrastructure(this IServiceCollection services, Func<string, string?> environment)
        => services
            .AddSingleton(SettingsFromEnvironment.Read(environment))
            .AddSingleton<ContextDatabase>()
            .AddSingleton<GitCli>()
            .AddSingleton<IScrubberFactory, RedactionScrubberFactory>()
            .AddSingleton<ISourceCatalog, ContextSourceCatalog>()
            .AddSingleton<IDocIndex, SqliteDocIndex>()
            .AddSingleton<SqliteGraphStore>()
            .AddSingleton<IGraphStore>(sp => sp.GetRequiredService<SqliteGraphStore>())
            .AddSingleton<IProposalRuns>(sp => sp.GetRequiredService<SqliteGraphStore>())
            .AddSingleton<IConceptHintStore, SqliteConceptHintStore>().AddSingleton<IConceptAnswerStore, SqliteConceptAnswerStore>()
            .AddSingleton<IConceptSynthesisStore, SqliteConceptSynthesisStore>()
            .AddSingleton<IIntentStore, SqliteIntentStore>()
            .AddSingleton<IRecordStore, SqliteRecordStore>()
            .AddSingleton<ISourceIdentityStore, SqliteSourceIdentityStore>().AddSingleton<ILibraryStore, SqliteLibraryStore>()
            .AddSingleton<ISourceViewers, LinearViewers>()
            .AddSingleton<ILinearLookups, LinearLookups>()
            .AddSingleton<ILinearLookupStore, SqliteLinearLookupStore>()
            .AddSingleton<ILinearProjectUpdateStore, SqliteLinearProjectUpdateStore>()
            .AddSingleton<ILinearProjectUpdates, LinearProjectUpdates>()
            .AddSingleton<ILinearIssueStore, SqliteLinearIssueStore>()
            .AddSingleton<ILinearIssueReads, LinearIssueReads>()
            .AddSingleton<ILinearLiveReads, LinearLiveReads>()
            .AddSingleton<ILinearAssignments, LinearAssignments>()
            .AddSingleton(static sp => sp.GetRequiredService<LinearSources>().CreateWrites())
            .AddSingleton<ILinearWrites>(static sp => sp.GetRequiredService<LinearWriteClient>())
            .AddSingleton<ILinearProjectWrites>(static sp => sp.GetRequiredService<LinearWriteClient>())
            .AddSingleton<ILinearProjectLiveReads, LinearProjectLiveReads>()
            .AddLibrarySources(environment)
            .AddSingleton<ILexicalLeg, SqliteLexicalLeg>()
            .AddSingleton<IRecordFeedCatalog, ContextRecordFeedCatalog>()
            .AddSingleton<IVectorMatrixCache, VectorMatrixCache>()
            .AddSingleton<IScopeRunStore, SqliteScopeRunStore>()
            .AddSingleton<IMapFileReader, MapFileReader>().AddSingleton<IMapSearchIndexFactory, SqliteMapSearchIndexFactory>()
            .AddSingleton<IExportStore, FileExportStore>()
            .AddSingleton<IStoreFiles, FileStoreFiles>().AddSingleton<IStoreUpkeep, SqliteStoreUpkeep>()
            .AddSingleton<IReviewFileStore, FileReviewFileStore>()
            .AddSingleton<ICurrentUser, OsCurrentUser>()
            .AddSingleton<IRepoReader, GitRepoReader>()
            .AddSingleton<IDefaultBranch, GitDefaultBranch>()
            .AddSingleton<IRepoRemote, GitRepoRemote>()
            .AddSingleton<ICodeSearch, GitCodeSearch>()
            .AddSingleton(GraphifyOptions.Default)
            .AddSingleton<IClusterSource, GraphifyClusterSource>()
            .AddSingleton<IProbeFileReader, ProbeFileReader>()
            .AddSingleton<IProbeReportStore, FileProbeReportStore>()
            .AddSingleton<IMergeHistory, GitMergeHistory>()
            .AddSingleton<IFileHistory, GitFileHistory>()
            .AddSingleton<IBriefSource, StoreBriefSource>()
            .AddSingleton<IAsOfDocs, AsOfDocsFactory>()
            .AddSingleton<IEvalStore, FileEvalStore>()
            .AddLinearSources(environment);

    private static IServiceCollection AddLinearSources(this IServiceCollection services, Func<string, string?> environment)
        => services.AddSingleton(sp => new LinearSources(new LinearSourceParts(
            LinearHttp.Client, environment, sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<LinearClient>>())
        {
            Credential = sp.GetService<ILinearReadCredential>(),   // Sindri's connection-first order (#2508), when the host registers one
        }));

    /// <summary>
    /// Adds the labeling pass ('context.labeling'): <see cref="ILabeler"/> over the host's <see cref="Core.Models.IModelPort"/>. The token cap
    /// ('context.labeling.maxTokens') arrives with each pass; a build asks the labeler only when the approved profile turns labeling on. The Jev pick and the route's prompt budget
    /// (<see cref="Core.Models.IChoicePort"/>, <see cref="Core.Models.IModelPromptBudget"/>) are used when the host registers them. The product-surface picker (<see cref="Core.Surfaces.ISurfacePicker"/>) sits beside the labeler.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddContextLabeling(this IServiceCollection services)
        => services
            .AddSingleton<ILabelCache>(sp => new SqliteLabelCache(sp.GetRequiredService<ContextDatabase>(), sp.GetRequiredService<TimeProvider>()))
            .AddSingleton<Core.Surfaces.ISurfacePickStore>(sp => new Surfaces.SqliteSurfacePickStore(sp.GetRequiredService<ContextDatabase>()))
            .AddSingleton<ILabeler>(sp => new CachingLabeler(
                new ModelLabeler(sp.GetRequiredService<Core.Models.IModelPort>(), sp.GetRequiredService<IScrubberFactory>(),
                    sp.GetService<Core.Models.IChoicePort>(), sp.GetService<Core.Models.IModelPromptBudget>()),
                sp.GetRequiredService<ILabelCache>(), sp.GetRequiredService<IScrubberFactory>(), sp.GetService<Core.Models.IChoicePort>()))
            .AddSingleton<Core.Surfaces.ISurfacePicker>(sp =>
                new Surfaces.SurfacePicker(sp.GetService<Core.Models.IChoicePort>(), sp.GetRequiredService<IScrubberFactory>()))
            .AddSingleton<IConceptNamer>(sp =>
                new ModelConceptNamer(sp.GetRequiredService<Core.Models.IModelPort>(), sp.GetRequiredService<IScrubberFactory>()));
}
